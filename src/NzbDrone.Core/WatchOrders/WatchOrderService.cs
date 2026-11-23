using System;
using System.Collections.Generic;
using System.Linq;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Community;
using NzbDrone.Core.Exceptions;
using NzbDrone.Core.Franchises;
using NzbDrone.Core.Messaging.Events;
using NzbDrone.Core.MetadataSource.Tmdb;
using NzbDrone.Core.Tv;
using NzbDrone.Core.Tv.Events;
using NzbDrone.Core.WatchOrders.Events;

namespace NzbDrone.Core.WatchOrders
{
    public interface IWatchOrderService
    {
        List<WatchOrder> GetForFranchise(int franchiseId);
        WatchOrder Get(int id);
        WatchOrder CreateCustom(int franchiseId, string name, bool isRoute, List<WatchOrderItem> items);
        WatchOrder UpdateCustom(WatchOrder order, List<WatchOrderItem> items);
        void Delete(int id);
        WatchOrder CopyAsCustom(int id, string name);
        void RecomputeReleaseOrder(int franchiseId);
        WatchOrder GetDefault(int franchiseId);

        // episodeId -> names of the routes that contain it while the default order does not
        Dictionary<int, List<string>> GetAlternateEpisodes(int franchiseId);

        // Franchise episodes monitored = exactly the order's in-library episodes; reports what changed so the caller can notify
        MonitorOrderResult MonitorOrder(int id);

        // Franchise merge: moves the orders of `fromFranchiseId` to `toFranchiseId` and returns the ids of the moved ones.
        // The release order of the merged franchise is dropped, the kept one is recomputed.
        List<int> MoveToFranchise(int fromFranchiseId, int toFranchiseId);

        // Episode groups of every distinct TMDB tv id in the franchise; throws TmdbNotConfiguredException without a key
        List<TmdbEpisodeGroupSummary> ListTmdbGroups(int franchiseId);

        // Creates, updates and deletes the Community orders of the franchise from the community data
        void SyncCommunityOrders(int franchiseId);

        // Same for every franchise
        void SyncCommunityOrders();

        // Creates or replaces (same group id) the franchise's Tmdb order; TMDB episodes without a franchise counterpart are counted, not stored
        TmdbImportResult ImportTmdbGroup(int franchiseId, string groupId);
    }

    public class MonitorOrderResult
    {
        // Episodes whose monitored flag was flipped
        public List<int> ChangedEpisodeIds { get; set; } = new List<int>();

        // Series (entries) holding at least one episode of the order
        public List<int> SeriesIds { get; set; } = new List<int>();
    }

    public class TmdbImportResult
    {
        public WatchOrder Order { get; set; }
        public int UnmappedCount { get; set; }
    }

    public class WatchOrderService : IWatchOrderService,
                                     IHandle<EpisodeInfoRefreshedEvent>,
                                     IHandle<SeriesDeletedEvent>,
                                     IHandle<CommunityDataUpdatedEvent>
    {
        private const string ReleaseOrderName = "Release order";

        // ponytail: one global lock keeps concurrent refreshes from creating two Release orders; shard per franchise if it ever hurts.
        private static readonly object ReleaseLock = new object();

        private readonly IWatchOrderRepository _orderRepository;
        private readonly IWatchOrderItemRepository _itemRepository;
        private readonly IFranchiseRepository _franchiseRepository;
        private readonly ISeriesService _seriesService;
        private readonly IEpisodeService _episodeService;
        private readonly ITmdbClient _tmdbClient;
        private readonly ICommunityDataService _communityDataService;
        private readonly IEventAggregator _eventAggregator;

        public WatchOrderService(IWatchOrderRepository orderRepository,
                                 IWatchOrderItemRepository itemRepository,
                                 IFranchiseRepository franchiseRepository,
                                 ISeriesService seriesService,
                                 IEpisodeService episodeService,
                                 ITmdbClient tmdbClient,
                                 ICommunityDataService communityDataService,
                                 IEventAggregator eventAggregator)
        {
            _orderRepository = orderRepository;
            _itemRepository = itemRepository;
            _franchiseRepository = franchiseRepository;
            _seriesService = seriesService;
            _episodeService = episodeService;
            _tmdbClient = tmdbClient;
            _communityDataService = communityDataService;
            _eventAggregator = eventAggregator;
        }

        public List<WatchOrder> GetForFranchise(int franchiseId)
        {
            var orders = _orderRepository.FindByFranchiseId(franchiseId).OrderBy(o => o.Id).ToList();
            var items = _itemRepository.FindByOrderIds(orders.Select(o => o.Id).ToList()).ToLookup(i => i.WatchOrderId);

            foreach (var order in orders)
            {
                order.Items = items[order.Id].ToList();
            }

            return orders;
        }

        public WatchOrder Get(int id)
        {
            var order = _orderRepository.Get(id);
            order.Items = _itemRepository.FindByOrderId(id);

            return order;
        }

        public WatchOrder CreateCustom(int franchiseId, string name, bool isRoute, List<WatchOrderItem> items)
        {
            // Throws when the franchise does not exist
            _franchiseRepository.Get(franchiseId);

            var requiredName = RequireName(name);
            ValidateCustomItems(franchiseId, items);

            var order = _orderRepository.Insert(new WatchOrder
            {
                FranchiseId = franchiseId,
                Name = requiredName,
                Kind = WatchOrderKind.Custom,
                IsRoute = isRoute,
                UpdatedAt = DateTime.UtcNow
            });

            var created = SetItems(order, items);
            _eventAggregator.PublishEvent(new WatchOrdersChangedEvent(franchiseId));

            return created;
        }

        public WatchOrder UpdateCustom(WatchOrder order, List<WatchOrderItem> items)
        {
            var stored = _orderRepository.Get(order.Id);

            if (stored.Kind != WatchOrderKind.Custom)
            {
                throw new BadRequestException("Only custom watch orders can be edited");
            }

            var requiredName = RequireName(order.Name);
            ValidateCustomItems(stored.FranchiseId, items);

            stored.Name = requiredName;
            stored.IsRoute = order.IsRoute;
            stored.UpdatedAt = DateTime.UtcNow;
            _orderRepository.Update(stored);

            var updated = SetItems(stored, items);
            _eventAggregator.PublishEvent(new WatchOrdersChangedEvent(stored.FranchiseId));

            return updated;
        }

        public void Delete(int id)
        {
            var order = _orderRepository.Get(id);

            if (order.Kind == WatchOrderKind.Release)
            {
                throw new BadRequestException("The release order cannot be deleted");
            }

            DeleteOrder(order);
            _eventAggregator.PublishEvent(new WatchOrdersChangedEvent(order.FranchiseId));
        }

        public WatchOrder CopyAsCustom(int id, string name)
        {
            var source = Get(id);

            return CreateCustom(source.FranchiseId, name, false, source.Items.Select(i => new WatchOrderItem { AniDbId = i.AniDbId, AniDbEpisodeNumber = i.AniDbEpisodeNumber, Note = i.Note }).ToList());
        }

        public void RecomputeReleaseOrder(int franchiseId)
        {
            if (_franchiseRepository.Find(franchiseId) == null)
            {
                return;
            }

            if (RebuildReleaseOrder(franchiseId))
            {
                _eventAggregator.PublishEvent(new WatchOrdersChangedEvent(franchiseId));
            }
        }

        // True when the stored Release order changed
        private bool RebuildReleaseOrder(int franchiseId)
        {
            lock (ReleaseLock)
            {
                var releaseOrders = _orderRepository.FindByFranchiseId(franchiseId).Where(o => o.Kind == WatchOrderKind.Release).OrderBy(o => o.Id).ToList();
                var items = BuildReleaseItems(franchiseId);

                if (!releaseOrders.Any() && !items.Any())
                {
                    return false;
                }

                // Idempotent: the same row is reused, any duplicate Release order is dropped.
                foreach (var duplicate in releaseOrders.Skip(1))
                {
                    DeleteOrder(duplicate);
                }

                var order = releaseOrders.FirstOrDefault() ?? new WatchOrder { FranchiseId = franchiseId, Name = ReleaseOrderName, Kind = WatchOrderKind.Release };

                // Nothing moved: keep the row and its items untouched.
                if (order.Id != 0 && _itemRepository.FindByOrderId(order.Id).Select(Key).SequenceEqual(items.Select(Key)))
                {
                    return releaseOrders.Count > 1;
                }

                order.UpdatedAt = DateTime.UtcNow;
                order = order.Id == 0 ? _orderRepository.Insert(order) : _orderRepository.Update(order);

                SetItems(order, items);

                return true;
            }
        }

        public WatchOrder GetDefault(int franchiseId)
        {
            return ChooseDefault(GetForFranchise(franchiseId), _franchiseRepository.Find(franchiseId)?.DefaultWatchOrderId);
        }

        public Dictionary<int, List<string>> GetAlternateEpisodes(int franchiseId)
        {
            var orders = GetForFranchise(franchiseId);
            var defaultId = ChooseDefault(orders, _franchiseRepository.Find(franchiseId)?.DefaultWatchOrderId)?.Id;
            var inDefault = orders.Where(o => o.Id == defaultId).SelectMany(o => o.Items).Select(Key).ToHashSet();
            var routes = orders.Where(o => o.IsRoute && o.Id != defaultId)
                               .Select(o => (o.Name, Keys: o.Items.Select(Key).ToHashSet()))
                               .ToList();
            var result = new Dictionary<int, List<string>>();

            if (!routes.Any())
            {
                return result;
            }

            foreach (var (episode, aniDbId) in FranchiseEpisodes(franchiseId))
            {
                var key = Key(aniDbId, EpisodeNumber(episode));

                if (inDefault.Contains(key))
                {
                    continue;
                }

                var names = routes.Where(r => r.Keys.Contains(key)).Select(r => r.Name).ToList();

                if (names.Any())
                {
                    result[episode.Id] = names;
                }
            }

            return result;
        }

        public MonitorOrderResult MonitorOrder(int id)
        {
            var order = Get(id);
            var wanted = order.Items.Select(Key).ToHashSet();
            var episodes = FranchiseEpisodes(order.FranchiseId);
            var inOrder = episodes.Where(e => wanted.Contains(Key(e.AniDbId, EpisodeNumber(e.Episode)))).Select(e => e.Episode).ToList();
            var others = episodes.Select(e => e.Episode).Except(inOrder).ToList();

            var monitor = inOrder.Where(e => !e.Monitored).Select(e => e.Id).ToList();
            var unmonitor = others.Where(e => e.Monitored).Select(e => e.Id).ToList();

            if (monitor.Any())
            {
                _episodeService.SetMonitored(monitor, true);
            }

            if (unmonitor.Any())
            {
                _episodeService.SetMonitored(unmonitor, false);
            }

            return new MonitorOrderResult
            {
                ChangedEpisodeIds = monitor.Concat(unmonitor).ToList(),
                SeriesIds = inOrder.Select(e => e.SeriesId).Distinct().ToList()
            };
        }

        public List<int> MoveToFranchise(int fromFranchiseId, int toFranchiseId)
        {
            var moved = new List<int>();
            var keep = _orderRepository.FindByFranchiseId(toFranchiseId);
            var keepFranchise = _franchiseRepository.Find(toFranchiseId);
            var mergedDefault = _franchiseRepository.Find(fromFranchiseId)?.DefaultWatchOrderId;

            foreach (var order in _orderRepository.FindByFranchiseId(fromFranchiseId))
            {
                // The kept franchise has its own release order; a source order it already carries must not appear twice.
                var counterpart = order.Kind == WatchOrderKind.Release || order.SourceRef.IsNullOrWhiteSpace()
                    ? null
                    : keep.FirstOrDefault(k => k.Kind == order.Kind && k.SourceRef == order.SourceRef);

                if (order.Kind == WatchOrderKind.Release || counterpart != null)
                {
                    DeleteOrder(order);

                    // The user's default was a dropped duplicate: keep it pointing at the same order in the kept franchise.
                    if (counterpart != null && order.Id == mergedDefault && keepFranchise != null && keepFranchise.DefaultWatchOrderId == null)
                    {
                        keepFranchise.DefaultWatchOrderId = counterpart.Id;
                        _franchiseRepository.SetFields(keepFranchise, f => f.DefaultWatchOrderId);
                    }

                    continue;
                }

                order.FranchiseId = toFranchiseId;
                _orderRepository.SetFields(order, o => o.FranchiseId);
                moved.Add(order.Id);
            }

            RecomputeReleaseOrder(toFranchiseId);
            SyncCommunityOrders(toFranchiseId);

            return moved;
        }

        public List<TmdbEpisodeGroupSummary> ListTmdbGroups(int franchiseId)
        {
            var ids = _seriesService.FindByFranchiseId(franchiseId).Select(s => s.TmdbId).Where(id => id > 0).Distinct();

            return ids.SelectMany(id => _tmdbClient.GetEpisodeGroups(id)).ToList();
        }

        public TmdbImportResult ImportTmdbGroup(int franchiseId, string groupId)
        {
            // Throws when the franchise does not exist
            _franchiseRepository.Get(franchiseId);

            var group = _tmdbClient.GetEpisodeGroup(groupId);
            var entries = _seriesService.FindByFranchiseId(franchiseId);
            var tmdbIds = entries.ToDictionary(s => s.Id, s => s.TmdbId);
            var start = entries.ToDictionary(s => s.Id, s => s.FirstAired ?? DateTime.MaxValue);
            var byTmdb = new Dictionary<(int, int, int), WatchOrderItem>();

            // Split cours can share a TMDB episode: the earliest entry (then lowest episode) wins, deterministically.
            foreach (var (episode, aniDbId) in FranchiseEpisodes(franchiseId).OrderBy(x => start[x.Episode.SeriesId]).ThenBy(x => x.Episode.SeriesId).ThenBy(x => x.Episode.EpisodeNumber))
            {
                if (episode.TmdbSeasonNumber.HasValue && episode.TmdbEpisodeNumber.HasValue)
                {
                    byTmdb.TryAdd((tmdbIds[episode.SeriesId], episode.TmdbSeasonNumber.Value, episode.TmdbEpisodeNumber.Value), new WatchOrderItem { AniDbId = aniDbId, AniDbEpisodeNumber = EpisodeNumber(episode) });
                }
            }

            var tmdbEpisodes = group.Groups.OrderBy(g => g.Order).SelectMany(g => g.Episodes.OrderBy(e => e.Order)).ToList();
            var items = tmdbEpisodes.Select(e => byTmdb.GetValueOrDefault((e.ShowId, e.SeasonNumber, e.EpisodeNumber))).Where(i => i != null).ToList();

            // Same lock as the release order: two concurrent imports must not insert the same group twice.
            TmdbImportResult result;

            lock (ReleaseLock)
            {
                var order = _orderRepository.FindByFranchiseId(franchiseId).OrderBy(o => o.Id).FirstOrDefault(o => o.Kind == WatchOrderKind.Tmdb && o.SourceRef == groupId)
                            ?? new WatchOrder { FranchiseId = franchiseId, Kind = WatchOrderKind.Tmdb, SourceRef = groupId };

                order.Name = group.Name.IsNotNullOrWhiteSpace() ? group.Name.Trim() : groupId;
                order.UpdatedAt = DateTime.UtcNow;
                order = order.Id == 0 ? _orderRepository.Insert(order) : _orderRepository.Update(order);

                result = new TmdbImportResult { Order = SetItems(order, items), UnmappedCount = tmdbEpisodes.Count - items.Count };
            }

            _eventAggregator.PublishEvent(new WatchOrdersChangedEvent(franchiseId));

            return result;
        }

        public void Handle(EpisodeInfoRefreshedEvent message)
        {
            if (message.Series.FranchiseId > 0)
            {
                RecomputeReleaseOrder(message.Series.FranchiseId);
                SyncCommunityOrders(message.Series.FranchiseId);
            }
        }

        public void Handle(SeriesDeletedEvent message)
        {
            foreach (var franchiseId in message.Series.Select(s => s.FranchiseId).Where(id => id > 0).Distinct())
            {
                RecomputeReleaseOrder(franchiseId);
            }
        }

        public void Handle(CommunityDataUpdatedEvent message)
        {
            SyncCommunityOrders();
        }

        public void SyncCommunityOrders()
        {
            foreach (var franchise in _franchiseRepository.All())
            {
                SyncCommunityOrders(franchise.Id);
            }
        }

        public void SyncCommunityOrders(int franchiseId)
        {
            if (_franchiseRepository.Find(franchiseId) == null)
            {
                return;
            }

            // Null = a community URL is set but nothing is loadable: keep what is stored. An empty list (feature disabled, or the data has no orders) deletes.
            var data = _communityDataService.GetWatchOrders();

            if (data == null)
            {
                return;
            }

            var aniDbIds = _seriesService.FindByFranchiseId(franchiseId).Select(s => s.AniDbId).ToHashSet();
            var wanted = data.Where(c => c.AniDbIds.Any(aniDbIds.Contains)).GroupBy(c => c.Id).ToDictionary(g => g.Key, g => g.First());

            var changed = false;

            // Same lock as the release order: concurrent syncs must not insert the same community order twice.
            lock (ReleaseLock)
            {
                var existing = _orderRepository.FindByFranchiseId(franchiseId).Where(o => o.Kind == WatchOrderKind.Community).OrderBy(o => o.Id).ToList();

                // Vanished from the community data, no longer applying to this franchise, or a duplicate row
                foreach (var stale in existing.Where(o => !wanted.ContainsKey(o.SourceRef ?? string.Empty)).Concat(existing.GroupBy(o => o.SourceRef).SelectMany(g => g.Skip(1))).Distinct())
                {
                    DeleteOrder(stale);
                    changed = true;
                }

                var kept = existing.GroupBy(o => o.SourceRef).Where(g => g.Key != null && wanted.ContainsKey(g.Key)).ToDictionary(g => g.Key, g => g.First());

                foreach (var community in wanted.Values)
                {
                    var items = community.Items.Select(i => new WatchOrderItem { AniDbId = i.Aid, AniDbEpisodeNumber = i.Ep.Trim() }).ToList();
                    var name = community.Name.Trim();
                    var order = kept.GetValueOrDefault(community.Id);

                    if (order != null && order.Name == name && order.IsRoute == community.IsRoute && order.IsDefault == community.IsDefault && _itemRepository.FindByOrderId(order.Id).Select(Key).SequenceEqual(items.Select(Key)))
                    {
                        continue;
                    }

                    order ??= new WatchOrder { FranchiseId = franchiseId, Kind = WatchOrderKind.Community, SourceRef = community.Id };
                    order.Name = name;
                    order.IsRoute = community.IsRoute;
                    order.IsDefault = community.IsDefault;
                    order.UpdatedAt = DateTime.UtcNow;
                    order = order.Id == 0 ? _orderRepository.Insert(order) : _orderRepository.Update(order);

                    SetItems(order, items);
                    changed = true;
                }
            }

            if (changed)
            {
                _eventAggregator.PublishEvent(new WatchOrdersChangedEvent(franchiseId));
            }
        }

        private List<WatchOrderItem> BuildReleaseItems(int franchiseId)
        {
            var entries = _seriesService.FindByFranchiseId(franchiseId);
            var start = entries.ToDictionary(s => s.Id, s => s.FirstAired);
            var aniDbIds = entries.ToDictionary(s => s.Id, s => s.AniDbId);

            return _episodeService.GetEpisodesBySeries(entries.Select(s => s.Id).ToList())
                                  .Where(e => e.EpisodeType == AniDbEpisodeType.Regular || e.EpisodeType == AniDbEpisodeType.Special)
                                  .Select(e => (Episode: e, Start: start[e.SeriesId] ?? DateTime.MaxValue))
                                  .OrderBy(x => x.Episode.AirDateUtc ?? (x.Start == DateTime.MaxValue ? x.Start : x.Start.AddDays(x.Episode.EpisodeNumber)))
                                  .ThenBy(x => x.Start)
                                  .ThenByDescending(x => x.Episode.SeasonNumber)
                                  .ThenBy(x => x.Episode.EpisodeNumber)
                                  .ThenBy(x => x.Episode.SeriesId)
                                  .Select(x => new WatchOrderItem
                                  {
                                      AniDbId = aniDbIds[x.Episode.SeriesId],
                                      AniDbEpisodeNumber = EpisodeNumber(x.Episode)
                                  })
                                  .ToList();
        }

        private List<(Episode Episode, int AniDbId)> FranchiseEpisodes(int franchiseId)
        {
            var aniDbIds = _seriesService.FindByFranchiseId(franchiseId).ToDictionary(s => s.Id, s => s.AniDbId);

            return _episodeService.GetEpisodesBySeries(aniDbIds.Keys.ToList()).Select(e => (e, aniDbIds[e.SeriesId])).ToList();
        }

        // Custom items must be well formed and point at an entry of the franchise: a library entry, or an AniDB id that
        // one of the franchise's orders already lists (community orders can include entries that are not in the library).
        private void ValidateCustomItems(int franchiseId, List<WatchOrderItem> items)
        {
            if (items == null || items.Count == 0)
            {
                return;
            }

            if (items.Any(i => i.AniDbId <= 0 || i.AniDbEpisodeNumber.IsNullOrWhiteSpace()))
            {
                throw new BadRequestException("Every watch order item needs an AniDB id and an episode number");
            }

            var allowed = _seriesService.FindByFranchiseId(franchiseId).Select(s => s.AniDbId).ToHashSet();
            var unknown = items.Select(i => i.AniDbId).Distinct().Where(aid => !allowed.Contains(aid)).ToList();

            if (unknown.Any())
            {
                var listed = _orderRepository.FindByFranchiseId(franchiseId).Select(o => o.Id).ToList();
                allowed.UnionWith(_itemRepository.FindByOrderIds(listed).Select(i => i.AniDbId));
                unknown = unknown.Where(aid => !allowed.Contains(aid)).ToList();
            }

            if (unknown.Any())
            {
                throw new BadRequestException($"AniDB id {unknown.First()} does not belong to this franchise");
            }
        }

        private WatchOrder SetItems(WatchOrder order, List<WatchOrderItem> items)
        {
            var position = 0;

            order.Items = (items ?? new List<WatchOrderItem>()).Select(i =>
            {
                if (i.AniDbId <= 0 || i.AniDbEpisodeNumber.IsNullOrWhiteSpace())
                {
                    throw new BadRequestException("Every watch order item needs an AniDB id and an episode number");
                }

                return new WatchOrderItem
                {
                    WatchOrderId = order.Id,
                    Position = position++,
                    AniDbId = i.AniDbId,
                    AniDbEpisodeNumber = i.AniDbEpisodeNumber.Trim(),
                    Note = i.Note
                };
            }).ToList();

            _itemRepository.ReplaceItems(order.Id, order.Items);

            return order;
        }

        private void DeleteOrder(WatchOrder order)
        {
            var franchise = _franchiseRepository.Find(order.FranchiseId);

            if (franchise?.DefaultWatchOrderId == order.Id)
            {
                franchise.DefaultWatchOrderId = null;
                _franchiseRepository.SetFields(franchise, f => f.DefaultWatchOrderId);
            }

            _itemRepository.ReplaceItems(order.Id, new List<WatchOrderItem>());
            _orderRepository.Delete(order.Id);
        }

        // chosen → community order flagged isDefault (persisted by the sync) → first non-route community order → release order
        private static WatchOrder ChooseDefault(List<WatchOrder> orders, int? chosen)
        {
            return orders.FirstOrDefault(o => o.Id == chosen)
                   ?? orders.FirstOrDefault(o => o.Kind == WatchOrderKind.Community && o.IsDefault)
                   ?? orders.FirstOrDefault(o => o.Kind == WatchOrderKind.Community && !o.IsRoute)
                   ?? orders.FirstOrDefault(o => o.Kind == WatchOrderKind.Release);
        }

        private static string RequireName(string name)
        {
            if (name.IsNullOrWhiteSpace())
            {
                throw new BadRequestException("A watch order needs a name");
            }

            return name.Trim();
        }

        private static string EpisodeNumber(Episode episode)
        {
            return episode.AniDbEpisodeNumber.IsNotNullOrWhiteSpace() ? episode.AniDbEpisodeNumber : episode.EpisodeNumber.ToString();
        }

        private static string Key(WatchOrderItem item) => Key(item.AniDbId, item.AniDbEpisodeNumber);

        private static string Key(int aniDbId, string epno) => $"{aniDbId}:{epno.ToUpperInvariant()}";
    }
}
