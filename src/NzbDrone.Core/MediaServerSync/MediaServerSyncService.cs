using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using NLog;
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
using NzbDrone.Core.ThingiProvider.Events;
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
                                          IHandle<EpisodeImportedEvent>,
                                          IHandle<ProviderDeletedEvent<INotification>>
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
        private readonly object _syncLock = new();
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

        // The remote collections/playlists stay on the server; only our bookkeeping goes.
        public void Handle(ProviderDeletedEvent<INotification> message)
        {
            lock (_syncLock)
            {
                _stateRepository.DeleteMany(_stateRepository.FindByNotification(message.ProviderId));
            }
        }

        public void Sync(IEnumerable<int> franchiseIds)
        {
            var ids = franchiseIds.Distinct().ToList();

            // One sync at a time: the debounce timer, manual calls and the remote state must not interleave.
            lock (_syncLock)
            {
                // Connection seam: one branch per server type (Plex joins with its own proxy).
                foreach (var definition in _notificationFactory.All())
                {
                    if (definition.Settings is not MediaBrowserSettings { IsValid: true } settings)
                    {
                        continue;
                    }

                    try
                    {
                        if (settings.SyncCollections || settings.SyncWatchOrderPlaylists)
                        {
                            SyncJellyfin(definition.Id, settings, ids);
                        }
                        else
                        {
                            // Both switched off: take down what was pushed earlier (nothing is left after the first time).
                            foreach (var state in _stateRepository.FindByNotification(definition.Id))
                            {
                                TryRemove(settings, state);
                            }
                        }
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
            var franchises = _franchiseService.All().ToDictionary(f => f.Id);

            // Franchises that were merged away or deleted: their remote objects go too.
            foreach (var orphan in _stateRepository.FindByNotification(notificationId).Where(s => !franchises.ContainsKey(s.FranchiseId)).ToList())
            {
                TryRemove(settings, orphan);
            }

            var idByPath = new Dictionary<string, string>(StringComparer.Ordinal);

            foreach (var item in _jellyfinProxy.GetLibraryItems(settings))
            {
                if (item.Path.IsNotNullOrWhiteSpace() && item.Id.IsNotNullOrWhiteSpace())
                {
                    idByPath.TryAdd(item.Path, item.Id);
                }
            }

            foreach (var franchiseId in franchiseIds)
            {
                if (!franchises.TryGetValue(franchiseId, out var franchise))
                {
                    continue;
                }

                try
                {
                    SyncFranchise(notificationId, settings, franchise, idByPath);
                }
                catch (Exception ex)
                {
                    _logger.Warn(ex, "Failed to sync franchise {0} to connection {1}", franchise.Title, notificationId);
                }
            }
        }

        private void SyncFranchise(int notificationId, MediaBrowserSettings settings, Franchise franchise, Dictionary<string, string> idByPath)
        {
            var series = _seriesService.FindByFranchiseId(franchise.Id).OrderBy(s => s.Id).ToList();
            var seriesById = series.ToDictionary(s => s.Id);
            var seriesIds = seriesById.Keys.ToList();
            var episodes = _episodeService.GetEpisodesBySeries(seriesIds);
            var filesById = _mediaFileService.GetFilesBySeriesIds(seriesIds).ToDictionary(f => f.Id);

            string Resolve(string path)
            {
                return path.IsNullOrWhiteSpace() ? null : idByPath.GetValueOrDefault(MediaBrowserService.MapPath(settings, path));
            }

            // EpisodeFile.Path is not loaded from the database; the file lives at series path + RelativePath.
            string ResolveEpisode(Episode episode)
            {
                return filesById.TryGetValue(episode.EpisodeFileId, out var file) && seriesById.TryGetValue(episode.SeriesId, out var s) && file.RelativePath.IsNotNullOrWhiteSpace()
                    ? Resolve(Path.Combine(s.Path, file.RelativePath))
                    : null;
            }

            var states = _stateRepository.FindByFranchise(notificationId, franchise.Id);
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

            SyncList(settings, states, notificationId, MediaServerSyncKind.Collection, franchise.Id, 0, franchise.Title, collectionIds.Distinct().ToList());

            var orders = settings.SyncWatchOrderPlaylists ? _watchOrderService.GetForFranchise(franchise.Id) : new List<WatchOrder>();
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

                SyncList(settings, states, notificationId, MediaServerSyncKind.Playlist, franchise.Id, order.Id, $"{franchise.Title} — {order.Name}", ids);
            }

            // Playlists of deleted orders (or of everything when playlists were switched off) and collections no longer wanted
            var keptOrderIds = orders.Select(o => o.Id).ToHashSet();

            foreach (var stale in states.Where(s => s.Kind == MediaServerSyncKind.Playlist ? !keptOrderIds.Contains(s.WatchOrderId) : !settings.SyncCollections).ToList())
            {
                Remove(settings, stale);
                states.Remove(stale);
            }
        }

        // `ids` empty = nothing of it is in the server library: no remote object should exist.
        private void SyncList(MediaBrowserSettings settings, List<MediaServerSyncState> states, int notificationId, MediaServerSyncKind kind, int franchiseId, int watchOrderId, string name, List<string> ids)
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

            if (state?.ContentHash == hash && state.RemoteName == name)
            {
                return;
            }

            string remoteId = null;

            if (state != null && state.RemoteName != name)
            {
                // Renaming needs the full item DTO on Jellyfin; delete and recreate instead.
                DeleteRemote(settings, state.RemoteId);
            }
            else if (state != null)
            {
                remoteId = Update(settings, state, ids);
            }

            remoteId ??= kind == MediaServerSyncKind.Collection
                ? _jellyfinProxy.CreateCollection(settings, name, ids)
                : _jellyfinProxy.CreatePlaylist(settings, name, ids);

            if (state == null)
            {
                state = new MediaServerSyncState
                {
                    NotificationId = notificationId,
                    Kind = kind,
                    FranchiseId = franchiseId,
                    WatchOrderId = watchOrderId
                };
            }

            state.RemoteId = remoteId;
            state.RemoteName = name;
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

        // Brings the existing remote object up to date; returns its id, or null when it was deleted/gone and must be created again.
        private string Update(MediaBrowserSettings settings, MediaServerSyncState state, List<string> ids)
        {
            try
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

                    return state.RemoteId;
                }

                // The playlist Move endpoint rejects API-key auth, so only appends are done in place; any other order change recreates it.
                var current = _jellyfinProxy.GetPlaylistItems(settings, state.RemoteId).Select(c => c.Id).ToList();

                if (ids.Count >= current.Count && ids.Take(current.Count).SequenceEqual(current))
                {
                    var tail = ids.Skip(current.Count).ToList();

                    if (tail.Any())
                    {
                        _jellyfinProxy.AddToPlaylist(settings, state.RemoteId, tail);
                    }

                    return state.RemoteId;
                }

                DeleteRemote(settings, state.RemoteId);

                return null;
            }
            catch (HttpException ex) when (IsGone(ex))
            {
                return null;
            }
        }

        // Jellyfin answers 404, or 400 for ids it cannot resolve, once the collection/playlist was deleted on the server.
        private static bool IsGone(HttpException ex)
        {
            return ex.Response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.BadRequest;
        }

        private void DeleteRemote(MediaBrowserSettings settings, string remoteId)
        {
            try
            {
                _jellyfinProxy.DeleteItem(settings, remoteId);
            }
            catch (HttpException ex) when (IsGone(ex))
            {
                // already gone
            }
        }

        private void Remove(MediaBrowserSettings settings, MediaServerSyncState state)
        {
            DeleteRemote(settings, state.RemoteId);
            _stateRepository.Delete(state);
        }

        private void TryRemove(MediaBrowserSettings settings, MediaServerSyncState state)
        {
            try
            {
                Remove(settings, state);
            }
            catch (Exception ex)
            {
                _logger.Warn(ex, "Failed to remove {0} {1} from the media server", state.Kind, state.RemoteName);
            }
        }
    }
}
