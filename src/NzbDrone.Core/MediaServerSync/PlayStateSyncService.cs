using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NLog;
using NzbDrone.Common.Disk;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.Messaging.Commands;
using NzbDrone.Core.Notifications;
using NzbDrone.Core.Notifications.Emby;
using NzbDrone.Core.Notifications.Plex.Server;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.MediaServerSync
{
    public class PlayStateSyncCommand : Command
    {
        public override bool SendUpdatesToClient => false;
    }

    // Reads what was played on each Jellyfin/Emby/Plex connection and hands the progress per anime entry to the AniList/MAL/Kitsu connections.
    public class PlayStateSyncService : IExecute<PlayStateSyncCommand>
    {
        private const int PlexMovieType = 1;
        private const int PlexEpisodeType = 4;

        private readonly INotificationFactory _notificationFactory;
        private readonly IMediaServerSyncStateRepository _stateRepository;
        private readonly MediaBrowserProxy _jellyfinProxy;
        private readonly IPlexServerProxy _plexProxy;
        private readonly ISeriesService _seriesService;
        private readonly IEpisodeService _episodeService;
        private readonly IMediaFileService _mediaFileService;
        private readonly Logger _logger;

        public PlayStateSyncService(INotificationFactory notificationFactory,
                                    IMediaServerSyncStateRepository stateRepository,
                                    MediaBrowserProxy jellyfinProxy,
                                    IPlexServerProxy plexProxy,
                                    ISeriesService seriesService,
                                    IEpisodeService episodeService,
                                    IMediaFileService mediaFileService,
                                    Logger logger)
        {
            _notificationFactory = notificationFactory;
            _stateRepository = stateRepository;
            _jellyfinProxy = jellyfinProxy;
            _plexProxy = plexProxy;
            _seriesService = seriesService;
            _episodeService = episodeService;
            _mediaFileService = mediaFileService;
            _logger = logger;
        }

        public void Execute(PlayStateSyncCommand message)
        {
            var targets = _notificationFactory.GetAvailableProviders().OfType<IProgressTarget>().ToList();

            // Nothing to feed: leave the cursors alone so plays made until a target is added are still read later.
            if (targets.Empty())
            {
                return;
            }

            // Like the collection sync: a connection used for media server features only has no triggers, so it is not "enabled" in the factory sense.
            foreach (var definition in _notificationFactory.All())
            {
                try
                {
                    Poll(definition, targets);
                }
                catch (Exception ex)
                {
                    _logger.Warn(ex, "Failed to read the play state of {0}", definition.Name);
                }
            }
        }

        private void Poll(NotificationDefinition definition, List<IProgressTarget> targets)
        {
            Func<DateTime?, List<string>> fetch;
            Func<string, string> map;

            switch (definition.Settings)
            {
                case MediaBrowserSettings { IsValid: true } s when s.UserId.IsNotNullOrWhiteSpace():
                    fetch = since => _jellyfinProxy.GetPlayedItems(s, since).Select(i => i.Path).ToList();
                    map = path => MediaBrowserService.MapPath(s, path);
                    break;
                case PlexServerSettings { IsValid: true } s:
                    fetch = since => FetchPlex(s, since);
                    map = path => MediaBrowserService.MapPath(s.MapFrom, s.MapTo, path);
                    break;
                default:
                    return;
            }

            var started = DateTime.UtcNow;
            var cursor = _stateRepository.FindByNotification(definition.Id).FirstOrDefault(s => s.Kind == MediaServerSyncKind.PlayStateCursor);
            var played = fetch(cursor?.LastSyncedAt).Where(p => p.IsNotNullOrWhiteSpace()).Distinct().ToList();

            // A target that failed gets the same plays again next time: the cursor stays where it was.
            if (played.Any() && !Apply(played, map, targets))
            {
                return;
            }

            if (cursor == null)
            {
                _stateRepository.Insert(new MediaServerSyncState
                {
                    NotificationId = definition.Id,
                    Kind = MediaServerSyncKind.PlayStateCursor,
                    RemoteName = string.Empty,
                    RemoteId = string.Empty,
                    ContentHash = string.Empty,
                    ItemIds = string.Empty,
                    LastSyncedAt = started
                });
            }
            else
            {
                cursor.LastSyncedAt = started;
                _stateRepository.Update(cursor);
            }
        }

        private List<string> FetchPlex(PlexServerSettings settings, DateTime? since)
        {
            return _plexProxy.GetSections(settings)
                             .SelectMany(section => _plexProxy.GetPlayedItems(settings, section.Id, section.Type == "movie" ? PlexMovieType : PlexEpisodeType, since))
                             .SelectMany(item => item.Media.SelectMany(m => m.Parts).Select(p => p.File))
                             .ToList();
        }

        // Returns false when a target could not be updated.
        private bool Apply(List<string> played, Func<string, string> map, List<IProgressTarget> targets)
        {
            // ponytail: loads every series; index series by folder if libraries get big enough for this to matter.
            var playedPaths = played.Select(p => new OsPath(p)).ToList();
            var candidates = _seriesService.GetAllSeries()
                                           .Where(s => s.Path.IsNotNullOrWhiteSpace())
                                           .Select(s => (Series: s, Root: new OsPath(map(s.Path))))
                                           .Where(s => playedPaths.Any(p => s.Root.Contains(p)))
                                           .Select(s => s.Series)
                                           .ToList();

            if (candidates.Empty())
            {
                return true;
            }

            var seriesById = candidates.ToDictionary(s => s.Id);
            var seriesIds = seriesById.Keys.ToList();
            var playedSet = played.ToHashSet(StringComparer.Ordinal);

            // EpisodeFile.Path is not loaded from the database; the file lives at series path + RelativePath.
            var playedFileIds = _mediaFileService.GetFilesBySeriesIds(seriesIds)
                                                 .Where(f => f.RelativePath.IsNotNullOrWhiteSpace() && playedSet.Contains(map(Path.Combine(seriesById[f.SeriesId].Path, f.RelativePath))))
                                                 .Select(f => f.Id)
                                                 .ToHashSet();

            var highest = _episodeService.GetEpisodesBySeries(seriesIds)
                                         .Where(e => playedFileIds.Contains(e.EpisodeFileId) && e.EpisodeType == AniDbEpisodeType.Regular)
                                         .Select(e => (e.SeriesId, Number: int.TryParse(e.AniDbEpisodeNumber, out var n) ? n : 0))
                                         .Where(e => e.Number > 0)
                                         .GroupBy(e => e.SeriesId, e => e.Number)
                                         .ToDictionary(g => g.Key, g => g.Max());

            var success = true;

            foreach (var (seriesId, number) in highest)
            {
                var entry = seriesById[seriesId];
                var completed = entry.EpisodeCount > 0 && number >= entry.EpisodeCount;

                foreach (var target in targets)
                {
                    try
                    {
                        target.UpdateProgress(entry, number, completed);
                    }
                    catch (Exception ex)
                    {
                        success = false;
                        _logger.Warn(ex, "Failed to write the progress of {0} to {1}", entry.Title, target);
                    }
                }
            }

            return success;
        }
    }
}
