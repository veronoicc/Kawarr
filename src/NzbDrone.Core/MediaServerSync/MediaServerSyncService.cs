using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using NLog;
using NzbDrone.Common.Disk;
using NzbDrone.Common.Extensions;
using NzbDrone.Common.Http;
using NzbDrone.Common.TPL;
using NzbDrone.Core.Franchises;
using NzbDrone.Core.Franchises.Events;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.MediaFiles.Events;
using NzbDrone.Core.Messaging.Events;
using NzbDrone.Core.Notifications;
using NzbDrone.Core.Notifications.Emby;
using NzbDrone.Core.Tv;
using NzbDrone.Core.WatchOrders;
using NzbDrone.Core.WatchOrders.Events;

namespace NzbDrone.Core.MediaServerSync
{
    public interface IMediaServerSyncService
    {
        // Pushes the collection and watch order playlists of the franchises to every connection that has syncing enabled
        void Sync(IEnumerable<int> franchiseIds);
    }

    public class MediaServerSyncService : IMediaServerSyncService,
                                          IHandle<WatchOrdersChangedEvent>,
                                          IHandle<FranchiseUpdatedEvent>,
                                          IHandle<EpisodeImportedEvent>
    {
        private static readonly TimeSpan DebounceDuration = TimeSpan.FromSeconds(60);

        private readonly INotificationFactory _notificationFactory;
        private readonly IMediaServerSyncStateRepository _stateRepository;
        private readonly MediaBrowserProxy _jellyfinProxy;
        private readonly IFranchiseService _franchiseService;
        private readonly IWatchOrderService _watchOrderService;
        private readonly ISeriesService _seriesService;
        private readonly IEpisodeService _episodeService;
        private readonly IMediaFileService _mediaFileService;
        private readonly Logger _logger;

        // ponytail: one shared 60 s window (fires 60 s after the first change) over a set of franchise ids; per-id timers if one busy franchise should not delay the others.
        private readonly Debouncer _debouncer;
        private readonly object _pendingLock = new();
        private readonly HashSet<int> _pending = new();
        private bool _pendingAll;

        public MediaServerSyncService(INotificationFactory notificationFactory,
                                      IMediaServerSyncStateRepository stateRepository,
                                      MediaBrowserProxy jellyfinProxy,
                                      IFranchiseService franchiseService,
                                      IWatchOrderService watchOrderService,
                                      ISeriesService seriesService,
                                      IEpisodeService episodeService,
                                      IMediaFileService mediaFileService,
                                      Logger logger)
        {
            _notificationFactory = notificationFactory;
            _stateRepository = stateRepository;
            _jellyfinProxy = jellyfinProxy;
            _franchiseService = franchiseService;
            _watchOrderService = watchOrderService;
            _seriesService = seriesService;
            _episodeService = episodeService;
            _mediaFileService = mediaFileService;
            _logger = logger;

            _debouncer = new Debouncer(Flush, DebounceDuration);
        }

        public void Handle(WatchOrdersChangedEvent message)
        {
            Queue(message.FranchiseId);
        }

        public void Handle(FranchiseUpdatedEvent message)
        {
            lock (_pendingLock)
            {
                _pendingAll = true;
            }

            _debouncer.Execute();
        }

        public void Handle(EpisodeImportedEvent message)
        {
            var franchiseId = message.EpisodeInfo?.Series?.FranchiseId ?? 0;

            if (franchiseId > 0)
            {
                Queue(franchiseId);
            }
        }

        public void Sync(IEnumerable<int> franchiseIds)
        {
            var ids = franchiseIds.Distinct().ToList();

            // Connection seam: one branch per server type (Plex joins with its own proxy).
            foreach (var definition in _notificationFactory.All())
            {
                if (definition.Settings is MediaBrowserSettings { IsValid: true } settings && (settings.SyncCollections || settings.SyncWatchOrderPlaylists))
                {
                    try
                    {
                        SyncJellyfin(definition.Id, settings, ids);
                    }
                    catch (Exception ex)
                    {
                        _logger.Warn(ex, "Failed to sync franchises to {0}", definition.Name);
                    }
                }
            }
        }

        private void Queue(int franchiseId)
        {
            lock (_pendingLock)
            {
                _pending.Add(franchiseId);
            }

            _debouncer.Execute();
        }

        private void Flush()
        {
            List<int> ids;

            lock (_pendingLock)
            {
                ids = _pendingAll ? null : _pending.ToList();
                _pending.Clear();
                _pendingAll = false;
            }

            try
            {
                Sync(ids ?? _franchiseService.All().Select(f => f.Id).ToList());
            }
            catch (Exception ex)
            {
                _logger.Warn(ex, "Media server sync failed");
            }
        }

        private void SyncJellyfin(int notificationId, MediaBrowserSettings settings, List<int> franchiseIds)
        {
            var idByPath = new Dictionary<string, string>(StringComparer.Ordinal);

            foreach (var item in _jellyfinProxy.GetLibraryItems(settings))
            {
                if (item.Path.IsNotNullOrWhiteSpace() && item.Id.IsNotNullOrWhiteSpace())
                {
                    idByPath.TryAdd(item.Path, item.Id);
                }
            }

            var franchises = _franchiseService.All().ToDictionary(f => f.Id);

            foreach (var franchiseId in franchiseIds)
            {
                if (!franchises.TryGetValue(franchiseId, out var franchise))
                {
                    continue;
                }

                var series = _seriesService.FindByFranchiseId(franchiseId).OrderBy(s => s.Id).ToList();
                var seriesIds = series.Select(s => s.Id).ToList();
                var episodes = _episodeService.GetEpisodesBySeries(seriesIds);
                var filesById = _mediaFileService.GetFilesBySeriesIds(seriesIds).ToDictionary(f => f.Id);

                string Resolve(string path)
                {
                    return idByPath.GetValueOrDefault(MapPath(settings, path));
                }

                string ResolveEpisode(Episode episode)
                {
                    return filesById.TryGetValue(episode.EpisodeFileId, out var file) ? Resolve(file.Path) : null;
                }

                var states = _stateRepository.FindByFranchise(notificationId, franchiseId);

                var collectionIds = new List<string>();

                if (settings.SyncCollections)
                {
                    foreach (var s in series)
                    {
                        // Series item by folder; movies only exist as items of their file.
                        var seriesItemId = Resolve(s.Path);

                        if (seriesItemId != null)
                        {
                            collectionIds.Add(seriesItemId);
                        }
                        else
                        {
                            collectionIds.AddRange(episodes.Where(e => e.SeriesId == s.Id).Select(ResolveEpisode).Where(id => id != null));
                        }
                    }
                }

                SyncList(notificationId, settings, states, MediaServerSyncKind.Collection, franchiseId, 0, franchise.Title, collectionIds.Distinct().ToList());

                var orders = settings.SyncWatchOrderPlaylists ? _watchOrderService.GetForFranchise(franchiseId) : new List<WatchOrder>();
                var seriesByAniDbId = series.GroupBy(s => s.AniDbId).ToDictionary(g => g.Key, g => g.First());
                var episodeLookup = episodes.ToLookup(e => (e.SeriesId, e.AniDbEpisodeNumber));

                foreach (var order in orders)
                {
                    var ids = order.Items
                                   .OrderBy(i => i.Position)
                                   .Select(i => seriesByAniDbId.TryGetValue(i.AniDbId, out var s)
                                       ? episodeLookup[(s.Id, i.AniDbEpisodeNumber)].Select(ResolveEpisode).FirstOrDefault(id => id != null)
                                       : null)
                                   .Where(id => id != null)
                                   .Distinct()
                                   .ToList();

                    SyncList(notificationId, settings, states, MediaServerSyncKind.Playlist, franchiseId, order.Id, $"{franchise.Title} — {order.Name}", ids);
                }

                // Playlists of deleted orders (or of everything when syncing was switched off) and collections no longer wanted
                var keptOrderIds = orders.Select(o => o.Id).ToHashSet();

                foreach (var stale in states.Where(s => s.Kind == MediaServerSyncKind.Playlist ? !keptOrderIds.Contains(s.WatchOrderId) : !settings.SyncCollections).ToList())
                {
                    Remove(settings, stale);
                }
            }
        }

        // `ids` empty = nothing of it is in the server library: no remote object should exist.
        private void SyncList(int notificationId, MediaBrowserSettings settings, List<MediaServerSyncState> states, MediaServerSyncKind kind, int franchiseId, int watchOrderId, string name, List<string> ids)
        {
            if (kind == MediaServerSyncKind.Collection && !settings.SyncCollections)
            {
                return;
            }

            var state = states.FirstOrDefault(s => s.Kind == kind && s.WatchOrderId == watchOrderId);

            if (ids.Empty())
            {
                if (state != null)
                {
                    Remove(settings, state);
                    states.Remove(state);
                }

                return;
            }

            var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join(",", ids))));

            if (state?.ContentHash == hash)
            {
                return;
            }

            if (state != null)
            {
                try
                {
                    Update(settings, state, ids);
                }
                catch (HttpException ex) when (ex.Response.StatusCode == HttpStatusCode.NotFound)
                {
                    // deleted on the server: start over
                    state.RemoteId = Create(settings, kind, name, ids);
                }
            }
            else
            {
                state = new MediaServerSyncState
                {
                    NotificationId = notificationId,
                    Kind = kind,
                    FranchiseId = franchiseId,
                    WatchOrderId = watchOrderId,
                    RemoteId = Create(settings, kind, name, ids)
                };
            }

            state.ContentHash = hash;
            state.ItemIds = string.Join(",", ids);
            state.LastSyncedAt = DateTime.UtcNow;

            if (state.Id == 0)
            {
                _stateRepository.Insert(state);
                states.Add(state);
            }
            else
            {
                _stateRepository.Update(state);
            }
        }

        private string Create(MediaBrowserSettings settings, MediaServerSyncKind kind, string name, List<string> ids)
        {
            return kind == MediaServerSyncKind.Collection
                ? _jellyfinProxy.CreateCollection(settings, name, ids)
                : _jellyfinProxy.CreatePlaylist(settings, name, ids);
        }

        private void Update(MediaBrowserSettings settings, MediaServerSyncState state, List<string> ids)
        {
            if (state.Kind == MediaServerSyncKind.Collection)
            {
                var old = state.ItemIds.Split(',', StringSplitOptions.RemoveEmptyEntries);
                var added = ids.Except(old).ToList();
                var removed = old.Except(ids).ToList();

                if (added.Any())
                {
                    _jellyfinProxy.AddToCollection(settings, state.RemoteId, added);
                }

                if (removed.Any())
                {
                    _jellyfinProxy.RemoveFromCollection(settings, state.RemoteId, removed);
                }

                return;
            }

            var current = _jellyfinProxy.GetPlaylistItems(settings, state.RemoteId);
            var stale = current.Where(c => !ids.Contains(c.Id)).Select(c => c.PlaylistItemId).ToList();
            var missing = ids.Except(current.Select(c => c.Id)).ToList();

            if (stale.Any())
            {
                _jellyfinProxy.RemoveFromPlaylist(settings, state.RemoteId, stale);
            }

            if (missing.Any())
            {
                _jellyfinProxy.AddToPlaylist(settings, state.RemoteId, missing);
            }

            if (stale.Any() || missing.Any())
            {
                current = _jellyfinProxy.GetPlaylistItems(settings, state.RemoteId);
            }

            for (var i = 0; i < ids.Count && i < current.Count; i++)
            {
                if (current[i].Id == ids[i])
                {
                    continue;
                }

                var entry = current.FirstOrDefault(c => c.Id == ids[i]);

                if (entry == null)
                {
                    continue;
                }

                _jellyfinProxy.MovePlaylistItem(settings, state.RemoteId, entry.PlaylistItemId, i);
                current.Remove(entry);
                current.Insert(i, entry);
            }
        }

        private void Remove(MediaBrowserSettings settings, MediaServerSyncState state)
        {
            try
            {
                _jellyfinProxy.DeleteItem(settings, state.RemoteId);
            }
            catch (HttpException ex) when (ex.Response.StatusCode == HttpStatusCode.NotFound)
            {
                // already gone
            }

            _stateRepository.Delete(state);
        }

        private static string MapPath(MediaBrowserSettings settings, string path)
        {
            var mapped = new OsPath(path);

            if (settings.MapTo.IsNotNullOrWhiteSpace())
            {
                mapped = new OsPath(settings.MapTo) + (mapped - new OsPath(settings.MapFrom));
            }

            return mapped.ToString();
        }
    }
}
