using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using NLog;
using NzbDrone.Common.Disk;
using NzbDrone.Common.Extensions;
using NzbDrone.Common.Http;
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

        // Plays are read from a little before the cursor: the cursor is Kawarr's clock, the play dates are the server's.
        private static readonly TimeSpan CursorMargin = TimeSpan.FromMinutes(5);

        private readonly INotificationFactory _notificationFactory;
        private readonly IMediaServerSyncStateRepository _stateRepository;
        private readonly MediaBrowserProxy _jellyfinProxy;
        private readonly IPlexServerProxy _plexProxy;
        private readonly ISeriesService _seriesService;
        private readonly IEpisodeService _episodeService;
        private readonly IMediaFileService _mediaFileService;
        private readonly INotificationStatusService _statusService;
        private readonly Logger _logger;

        public PlayStateSyncService(INotificationFactory notificationFactory,
                                    IMediaServerSyncStateRepository stateRepository,
                                    MediaBrowserProxy jellyfinProxy,
                                    IPlexServerProxy plexProxy,
                                    ISeriesService seriesService,
                                    IEpisodeService episodeService,
                                    IMediaFileService mediaFileService,
                                    INotificationStatusService statusService,
                                    Logger logger)
        {
            _notificationFactory = notificationFactory;
            _stateRepository = stateRepository;
            _jellyfinProxy = jellyfinProxy;
            _plexProxy = plexProxy;
            _seriesService = seriesService;
            _episodeService = episodeService;
            _mediaFileService = mediaFileService;
            _statusService = statusService;
            _logger = logger;
        }

        public void Execute(PlayStateSyncCommand message)
        {
            // A target that keeps failing is backed off by the status service like any other connection.
            var blocked = _statusService.GetBlockedProviders().Select(s => s.ProviderId).ToHashSet();

            var targets = _notificationFactory.GetAvailableProviders()
                                              .Where(n => n is IProgressTarget && !blocked.Contains(n.Definition.Id))
                                              .Select(n => new ProgressTargetConnection { Id = n.Definition.Id, Name = n.Definition.Name, Tags = n.Definition.Tags, Target = (IProgressTarget)n })
                                              .ToList();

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

        // One cursor per (media server connection, target): a failing target holds back only its own cursor.
        // A target without a cursor starts now, plays from before it was added are not written.
        private void Poll(NotificationDefinition definition, List<ProgressTargetConnection> targets)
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
            var cursors = _stateRepository.FindByNotification(definition.Id).Where(s => s.Kind == MediaServerSyncKind.PlayStateCursor).ToDictionary(s => s.WatchOrderId);
            var active = new List<ProgressTargetConnection>();

            foreach (var target in targets)
            {
                if (cursors.ContainsKey(target.Id))
                {
                    active.Add(target);
                }
                else
                {
                    _stateRepository.Insert(new MediaServerSyncState
                    {
                        NotificationId = definition.Id,
                        Kind = MediaServerSyncKind.PlayStateCursor,
                        WatchOrderId = target.Id,
                        RemoteName = string.Empty,
                        RemoteId = string.Empty,
                        ContentHash = string.Empty,
                        ItemIds = string.Empty,
                        LastSyncedAt = started
                    });
                }
            }

            if (active.Empty())
            {
                return;
            }

            // The oldest cursor decides what is read, minus a margin for clock skew between Kawarr and the server; a target that is further along re-reads plays it already has, which is harmless (progress never goes down).
            var played = fetch(active.Min(t => cursors[t.Id].LastSyncedAt) - CursorMargin).Where(p => p.IsNotNullOrWhiteSpace()).Distinct().ToList();
            var ok = active.ToDictionary(t => t.Id, _ => true);

            if (played.Any())
            {
                Apply(played, map, active, ok);
            }

            foreach (var target in active.Where(t => ok[t.Id]))
            {
                if (played.Any())
                {
                    _statusService.RecordSuccess(target.Id);
                }

                cursors[target.Id].LastSyncedAt = started;
                _stateRepository.Update(cursors[target.Id]);
            }
        }

        private List<string> FetchPlex(PlexServerSettings settings, DateTime? since)
        {
            return _plexProxy.GetSections(settings)
                             .SelectMany(section => _plexProxy.GetPlayedItems(settings, section.Id, section.Type == "movie" ? PlexMovieType : PlexEpisodeType, since))
                             .SelectMany(item => item.Media.SelectMany(m => m.Parts).Select(p => p.File))
                             .ToList();
        }

        // Writes the progress to every target that wants the entry; targets that fail are marked false in `ok` and skipped for the rest of the poll.
        private void Apply(List<string> played, Func<string, string> map, List<ProgressTargetConnection> targets, Dictionary<int, bool> ok)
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
                return;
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

            foreach (var (seriesId, number) in highest)
            {
                var entry = seriesById[seriesId];
                var completed = entry.EpisodeCount > 0 && number >= entry.EpisodeCount;

                // Same rule as for event notifications: a connection with tags only handles entries that share one.
                foreach (var target in targets.Where(t => ok[t.Id] && (t.Tags.Empty() || t.Tags.Intersect(entry.Tags).Any())))
                {
                    try
                    {
                        target.Target.UpdateProgress(entry, number, completed);
                    }
                    catch (HttpException ex) when ((int)ex.Response.StatusCode is >= 400 and < 500 && ex.Response.StatusCode != HttpStatusCode.Unauthorized)
                    {
                        // The remote refused this one entry (unknown id, locked list...): not the target's fault, so the others still go through.
                        _logger.Warn("{0} rejected {1} ({2}), skipping it", target.Name, entry.Title, (int)ex.Response.StatusCode);
                    }
                    catch (Exception ex)
                    {
                        ok[target.Id] = false;
                        _statusService.RecordFailure(target.Id);
                        _logger.Warn(ex, "Failed to write the progress of {0} to {1}", entry.Title, target.Name);
                    }
                }
            }
        }

        private class ProgressTargetConnection
        {
            public int Id { get; init; }
            public string Name { get; init; }
            public HashSet<int> Tags { get; init; }
            public IProgressTarget Target { get; init; }
        }
    }
}
