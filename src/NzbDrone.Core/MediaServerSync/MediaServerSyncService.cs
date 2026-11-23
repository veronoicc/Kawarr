using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using NLog;
using NzbDrone.Common.Extensions;
using NzbDrone.Common.TPL;
using NzbDrone.Core.Franchises;
using NzbDrone.Core.Franchises.Events;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.MediaFiles.Events;
using NzbDrone.Core.Messaging.Events;
using NzbDrone.Core.Notifications;
using NzbDrone.Core.Notifications.Emby;
using NzbDrone.Core.Notifications.Plex.Server;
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
        private readonly IPlexServerProxy _plexProxy;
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
                                      IPlexServerProxy plexProxy,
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
            _plexProxy = plexProxy;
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

                // The deleted connection may also have been a progress target with a cursor on every media server.
                _stateRepository.DeleteMany(_stateRepository.FindPlayStateCursorsOfTarget(message.ProviderId));
            }
        }

        public void Sync(IEnumerable<int> franchiseIds)
        {
            var ids = franchiseIds.Distinct().ToList();

            // One sync at a time: the debounce timer, manual calls and the remote state must not interleave.
            lock (_syncLock)
            {
                foreach (var definition in _notificationFactory.All())
                {
                    // Connection seam: one operations object per server type.
                    IMediaServerOperations ops = definition.Settings switch
                    {
                        MediaBrowserSettings { IsValid: true } s => new JellyfinOperations(_jellyfinProxy, s),
                        PlexServerSettings { IsValid: true } s => new PlexOperations(_plexProxy, s),
                        _ => null
                    };

                    if (ops == null)
                    {
                        continue;
                    }

                    try
                    {
                        if (ops.SyncCollections || ops.SyncWatchOrderPlaylists)
                        {
                            SyncConnection(definition.Id, ops, ids);
                        }
                        else
                        {
                            // Both switched off: take down what was pushed earlier (nothing is left after the first time).
                            foreach (var state in _stateRepository.FindByNotification(definition.Id).Where(s => s.Kind != MediaServerSyncKind.PlayStateCursor))
                            {
                                TryRemove(ops, state);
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

        private void SyncConnection(int notificationId, IMediaServerOperations ops, List<int> franchiseIds)
        {
            ops.Prepare();

            var franchises = _franchiseService.All().ToDictionary(f => f.Id);

            // Franchises that were merged away or deleted: their remote objects go too.
            foreach (var orphan in _stateRepository.FindByNotification(notificationId).Where(s => s.Kind != MediaServerSyncKind.PlayStateCursor && !franchises.ContainsKey(s.FranchiseId)).ToList())
            {
                TryRemove(ops, orphan);
            }

            foreach (var franchiseId in franchiseIds)
            {
                if (!franchises.TryGetValue(franchiseId, out var franchise))
                {
                    continue;
                }

                try
                {
                    SyncFranchise(notificationId, ops, franchise);
                }
                catch (Exception ex)
                {
                    _logger.Warn(ex, "Failed to sync franchise {0} to connection {1}", franchise.Title, notificationId);
                }
            }
        }

        private void SyncFranchise(int notificationId, IMediaServerOperations ops, Franchise franchise)
        {
            var series = _seriesService.FindByFranchiseId(franchise.Id).OrderBy(s => s.Id).ToList();
            var seriesById = series.ToDictionary(s => s.Id);
            var seriesIds = seriesById.Keys.ToList();
            var episodes = _episodeService.GetEpisodesBySeries(seriesIds);
            var filesById = _mediaFileService.GetFilesBySeriesIds(seriesIds).ToDictionary(f => f.Id);

            // EpisodeFile.Path is not loaded from the database; the file lives at series path + RelativePath.
            string ResolveEpisode(Episode episode, Func<string, string> resolve)
            {
                return filesById.TryGetValue(episode.EpisodeFileId, out var file) && seriesById.TryGetValue(episode.SeriesId, out var s) && file.RelativePath.IsNotNullOrWhiteSpace()
                    ? resolve(Path.Combine(s.Path, file.RelativePath))
                    : null;
            }

            var states = _stateRepository.FindByFranchise(notificationId, franchise.Id);

            // What should exist remotely: slot = watch order id for playlists, see IMediaServerOperations.CollectionSlot for collections.
            var wanted = new List<(MediaServerSyncKind Kind, int Slot, string Name, List<string> Ids)>();

            if (ops.SyncCollections)
            {
                var collectionIds = new List<string>();

                foreach (var s in series)
                {
                    // Series item by folder; movies only exist as items of their file.
                    var seriesItemId = s.Path.IsNullOrWhiteSpace() ? null : ops.FolderId(s.Path);

                    if (seriesItemId != null)
                    {
                        collectionIds.Add(seriesItemId);
                    }
                    else
                    {
                        collectionIds.AddRange(episodes.Where(e => e.SeriesId == s.Id).Select(e => ResolveEpisode(e, ops.CollectableFileId)).Where(id => id != null));
                    }
                }

                wanted.AddRange(collectionIds.Distinct().GroupBy(ops.CollectionSlot).Select(g => (MediaServerSyncKind.Collection, g.Key, franchise.Title, g.ToList())));
            }

            var orders = ops.SyncWatchOrderPlaylists ? _watchOrderService.GetForFranchise(franchise.Id) : new List<WatchOrder>();
            var seriesByAniDbId = series.GroupBy(s => s.AniDbId).ToDictionary(g => g.Key, g => g.First());
            var episodeLookup = episodes.ToLookup(e => (e.SeriesId, e.AniDbEpisodeNumber));

            foreach (var order in orders)
            {
                var ids = order.Items
                               .OrderBy(i => i.Position)
                               .Select(i => seriesByAniDbId.TryGetValue(i.AniDbId, out var s)
                                   ? episodeLookup[(s.Id, i.AniDbEpisodeNumber)].Select(e => ResolveEpisode(e, ops.FileId)).FirstOrDefault(id => id != null)
                                   : null)
                               .Where(id => id != null)
                               .Distinct()
                               .ToList();

                wanted.Add((MediaServerSyncKind.Playlist, order.Id, $"{franchise.Title} — {order.Name}", ids));
            }

            // `ids` empty = nothing of it is in the server library: no remote object should exist.
            wanted.RemoveAll(w => w.Ids.Empty());

            foreach (var (kind, slot, name, ids) in wanted)
            {
                SyncList(ops, states, notificationId, kind, franchise.Id, slot, name, ids);
            }

            // Everything pushed earlier that is not wanted any more: deleted orders, switched-off flags, emptied lists, collections of vanished libraries
            foreach (var stale in states.Where(s => !wanted.Any(w => w.Kind == s.Kind && w.Slot == s.WatchOrderId)).ToList())
            {
                Remove(ops, stale);
                states.Remove(stale);
            }
        }

        private void SyncList(IMediaServerOperations ops, List<MediaServerSyncState> states, int notificationId, MediaServerSyncKind kind, int franchiseId, int slot, string name, List<string> ids)
        {
            var state = states.FirstOrDefault(s => s.Kind == kind && s.WatchOrderId == slot);
            var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join(",", ids))));

            if (state?.ContentHash == hash && state.RemoteName == name)
            {
                return;
            }

            string remoteId = null;

            if (state != null && state.RemoteName != name)
            {
                // Renaming needs the full item DTO on Jellyfin; delete and recreate instead.
                DeleteRemote(ops, kind, state.RemoteId);
            }
            else if (state != null)
            {
                remoteId = Update(ops, state, name, ids);
            }

            remoteId ??= kind == MediaServerSyncKind.Collection
                ? ops.CreateCollection(slot, name, ids)
                : ops.CreatePlaylist(name, ids);

            if (state == null)
            {
                state = new MediaServerSyncState
                {
                    NotificationId = notificationId,
                    Kind = kind,
                    FranchiseId = franchiseId,
                    WatchOrderId = slot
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
        private string Update(IMediaServerOperations ops, MediaServerSyncState state, string name, List<string> ids)
        {
            try
            {
                if (state.Kind == MediaServerSyncKind.Collection)
                {
                    var old = state.ItemIds.Split(',', StringSplitOptions.RemoveEmptyEntries);

                    ops.UpdateCollection(state.RemoteId, ids.Except(old).ToList(), old.Except(ids).ToList());

                    return state.RemoteId;
                }

                return ops.UpdatePlaylist(state.RemoteId, name, ids);
            }
            catch (Exception ex) when (ops.IsGone(ex))
            {
                // A 400 may only mean an item id vanished while the object itself is still there: take it down so recreating cannot leave a duplicate.
                DeleteRemote(ops, state.Kind, state.RemoteId);

                return null;
            }
        }

        private static void DeleteRemote(IMediaServerOperations ops, MediaServerSyncKind kind, string remoteId)
        {
            try
            {
                ops.Delete(kind, remoteId);
            }
            catch (Exception ex) when (ops.IsGone(ex))
            {
                // already gone
            }
        }

        private void Remove(IMediaServerOperations ops, MediaServerSyncState state)
        {
            DeleteRemote(ops, state.Kind, state.RemoteId);
            _stateRepository.Delete(state);
        }

        private void TryRemove(IMediaServerOperations ops, MediaServerSyncState state)
        {
            try
            {
                Remove(ops, state);
            }
            catch (Exception ex)
            {
                _logger.Warn(ex, "Failed to remove {0} {1} from the media server", state.Kind, state.RemoteName);
            }
        }
    }
}
