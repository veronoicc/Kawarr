using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Xml;
using NLog;
using NzbDrone.Common.Extensions;
using NzbDrone.Common.Http;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.Configuration.Events;
using NzbDrone.Core.Exceptions;
using NzbDrone.Core.Franchises.Events;
using NzbDrone.Core.Messaging.Events;
using NzbDrone.Core.MetadataSource;
using NzbDrone.Core.MetadataSource.AniDb;
using NzbDrone.Core.Tv;
using NzbDrone.Core.WatchOrders;
using NzbDrone.Core.WatchOrders.Events;

namespace NzbDrone.Core.Franchises
{
    public interface IFranchiseService
    {
        Franchise GetOrCreateForSeries(Series series);
        void Recompute(int franchiseId);
        List<MainStoryEntry> GetMainStoryChain(int franchiseId);
        List<MainStoryEntry> GetCachedMainStoryChain(int franchiseId);
        List<int> GetMemberAniDbIds(int aniDbId);
        Franchise Get(int id);
        List<Franchise> All();
        Franchise Update(Franchise franchise);
        Franchise SetPathIfEmpty(int franchiseId, string path);
        void MovePath(int franchiseId, string sourcePath, string destinationPath);
    }

    public class FranchiseService : IFranchiseService, IHandleAsync<ConfigSavedEvent>
    {
        // ponytail: 60-entry BFS cap; raise or page if a real franchise exceeds it
        private const int MaxEntries = 60;

        private static readonly HashSet<AnimeRelationType> MembershipRelations = new HashSet<AnimeRelationType>
        {
            AnimeRelationType.Sequel,
            AnimeRelationType.Prequel,
            AnimeRelationType.SideStory,
            AnimeRelationType.ParentStory,
            AnimeRelationType.Summary,
            AnimeRelationType.FullStory,
            AnimeRelationType.AlternativeVersion
        };

        private static readonly HashSet<AnimeFormat> FranchiseTitleFormats = new HashSet<AnimeFormat> { AnimeFormat.TvSeries, AnimeFormat.Ona, AnimeFormat.Ova };
        private static readonly HashSet<AnimeFormat> MainStoryFormats = new HashSet<AnimeFormat> { AnimeFormat.TvSeries, AnimeFormat.TvShort, AnimeFormat.Ona };

        private static readonly object ResolveLock = new object();

        private readonly IFranchiseRepository _franchiseRepository;
        private readonly IAnimeRelationRepository _relationRepository;
        private readonly ISeriesService _seriesService;
        private readonly IAniDbHttpClient _aniDb;
        private readonly IAniDbCacheRepository _aniDbCache;
        private readonly IConfigService _configService;
        private readonly IWatchOrderService _watchOrderService;
        private readonly IEventAggregator _eventAggregator;
        private readonly Logger _logger;

        public FranchiseService(IFranchiseRepository franchiseRepository,
                                IAnimeRelationRepository relationRepository,
                                ISeriesService seriesService,
                                IAniDbHttpClient aniDb,
                                IAniDbCacheRepository aniDbCache,
                                IConfigService configService,
                                IWatchOrderService watchOrderService,
                                IEventAggregator eventAggregator,
                                Logger logger)
        {
            _franchiseRepository = franchiseRepository;
            _relationRepository = relationRepository;
            _seriesService = seriesService;
            _aniDb = aniDb;
            _aniDbCache = aniDbCache;
            _configService = configService;
            _watchOrderService = watchOrderService;
            _eventAggregator = eventAggregator;
            _logger = logger;
        }

        public Franchise GetOrCreateForSeries(Series series)
        {
            var franchise = Resolve(new[] { series.AniDbId }, series, out var changed);

            if (series.FranchiseId != franchise.Id)
            {
                series.FranchiseId = franchise.Id;
                changed = true;

                // Not yet inserted (Id 0) when called from the add flow; the insert persists it.
                if (series.Id > 0)
                {
                    _seriesService.SetFranchiseId(series);
                }
            }

            PublishIfChanged(changed);

            return franchise;
        }

        public void Recompute(int franchiseId)
        {
            var entries = _seriesService.FindByFranchiseId(franchiseId);

            if (entries.Any())
            {
                var franchise = Resolve(entries.Select(s => s.AniDbId), entries.First(), out var changed);

                // A concurrent merge or a stale whole-row write can leave an entry on a deleted franchise: repoint every member.
                var repointed = false;

                foreach (var entry in entries.Where(s => s.FranchiseId != franchise.Id))
                {
                    entry.FranchiseId = franchise.Id;
                    _seriesService.SetFranchiseId(entry);
                    repointed = true;
                }

                if (repointed)
                {
                    // Membership of the surviving franchise changed outside Merge: its release and community orders are stale.
                    _watchOrderService.RecomputeReleaseOrder(franchise.Id);
                    _watchOrderService.SyncCommunityOrders(franchise.Id);
                }

                PublishIfChanged(changed || repointed);
            }
        }

        public List<int> GetMemberAniDbIds(int aniDbId)
        {
            return Walk(new[] { aniDbId }).Select(n => n.AniDbId).ToList();
        }

        // Entries reachable from the earliest TV/ONA member by Sequel edges, ordered by start date, over every BFS member
        // (in the library or not) so absolute numbering counts entries that are not added yet.
        public List<MainStoryEntry> GetMainStoryChain(int franchiseId)
        {
            return BuildMainStoryChain(franchiseId, false);
        }

        // Same chain from cached AniDB XML only: no fetch, no DB write, safe on the release parse path.
        // Null when any franchise member has no cached XML, because the chain could then end or start at the wrong entry.
        public List<MainStoryEntry> GetCachedMainStoryChain(int franchiseId)
        {
            return BuildMainStoryChain(franchiseId, true);
        }

        private List<MainStoryEntry> BuildMainStoryChain(int franchiseId, bool cachedOnly)
        {
            var library = _seriesService.FindByFranchiseId(franchiseId);

            if (!library.Any())
            {
                return new List<MainStoryEntry>();
            }

            var libraryByAniDbId = library.ToDictionary(s => s.AniDbId);

            // The library's own format (AniList can refine AniDB's) wins when known.
            var uncached = new List<int>();
            var main = Walk(libraryByAniDbId.Keys, libraryByAniDbId.Keys.ToHashSet(), cachedOnly, uncached)
                .Where(n => MainStoryFormats.Contains(libraryByAniDbId.TryGetValue(n.AniDbId, out var s) && s.Format != AnimeFormat.Unknown ? s.Format : n.Format))
                .ToDictionary(n => n.AniDbId);

            // Read-only mode cannot place a sequel/prequel without cached XML, so the chain (and its final entry) is unknown
            if (uncached.Any())
            {
                return null;
            }

            // The earliest main story member whose Sequel closure holds a library entry starts the chain, so an earlier
            // unrelated parent story or alternative version outside the library cannot reset the numbering.
            var chain = new List<Node>();

            foreach (var candidate in main.Values.OrderBy(n => n.Start ?? DateTime.MaxValue).ThenBy(n => n.AniDbId))
            {
                chain = SequelClosure(candidate, main);

                if (chain.Any(n => libraryByAniDbId.ContainsKey(n.AniDbId)))
                {
                    break;
                }

                chain.Clear();
            }

            var offset = 0;
            var entries = new List<MainStoryEntry>();

            foreach (var node in chain.OrderBy(n => n.Start ?? DateTime.MaxValue).ThenBy(n => n.AniDbId))
            {
                entries.Add(new MainStoryEntry(node.AniDbId, libraryByAniDbId.TryGetValue(node.AniDbId, out var series) ? series.Id : null, node.Count, offset));
                offset += node.Count;
            }

            return entries;
        }

        private static List<Node> SequelClosure(Node start, Dictionary<int, Node> main)
        {
            var chain = new List<Node> { start };
            var queue = new Queue<Node>();
            queue.Enqueue(start);

            while (queue.Count > 0)
            {
                foreach (var sequel in queue.Dequeue().Sequels)
                {
                    if (main.TryGetValue(sequel, out var next) && chain.None(c => c.AniDbId == next.AniDbId))
                    {
                        chain.Add(next);
                        queue.Enqueue(next);
                    }
                }
            }

            return chain;
        }

        public Franchise Get(int id)
        {
            return _franchiseRepository.Get(id);
        }

        public List<Franchise> All()
        {
            return _franchiseRepository.All().ToList();
        }

        public Franchise Update(Franchise franchise)
        {
            var previousDefault = _franchiseRepository.Find(franchise.Id)?.DefaultWatchOrderId;
            var updated = _franchiseRepository.Update(franchise);

            _eventAggregator.PublishEvent(new FranchiseUpdatedEvent());

            if (previousDefault != franchise.DefaultWatchOrderId)
            {
                _eventAggregator.PublishEvent(new WatchOrdersChangedEvent(franchise.Id));
            }

            return updated;
        }

        // The first entry added in the franchise layout fixes the franchise folder; later entries join it.
        public Franchise SetPathIfEmpty(int franchiseId, string path)
        {
            // A franchise merge can have removed it since it was resolved; the entries keep their own paths then.
            var franchise = _franchiseRepository.Find(franchiseId);

            if (franchise != null && franchise.Path.IsNullOrWhiteSpace())
            {
                franchise.Path = path;

                // Path only: a full update could overwrite a concurrent PUT of the user settings.
                _franchiseRepository.SetFields(franchise, f => f.Path);
            }

            return franchise;
        }

        // The franchise folder moved: follow it, unless the franchise folder is somewhere else than the moved folder.
        public void MovePath(int franchiseId, string sourcePath, string destinationPath)
        {
            var franchise = _franchiseRepository.Find(franchiseId);

            if (franchise?.Path.IsNotNullOrWhiteSpace() == true && franchise.Path.PathEquals(sourcePath))
            {
                franchise.Path = destinationPath;
                _franchiseRepository.SetFields(franchise, f => f.Path);
                _eventAggregator.PublishEvent(new FranchiseUpdatedEvent());
            }
        }

        // Finds or creates the franchise for the BFS membership of the start entries, merging franchises that the BFS joins.
        // changed: the franchise was created, merged, retitled or re-rooted (members or path moved).
        private Franchise Resolve(IEnumerable<int> startAniDbIds, Series seed, out bool changed)
        {
            // ponytail: one global lock serialises franchise resolution so concurrent adds cannot create duplicate franchises; the AniDB walk runs under it, shard per franchise if that ever hurts.
            lock (ResolveLock)
            {
                return ResolveLocked(startAniDbIds, seed, out changed);
            }
        }

        // The title index caches per-franchise data, so only a real change invalidates it.
        private void PublishIfChanged(bool changed)
        {
            if (changed)
            {
                _eventAggregator.PublishEvent(new FranchiseUpdatedEvent());
            }
        }

        // Recomputes the stored title of every franchise from its root entry's cached XML (TitleLanguage changed).
        // Async and lock-free: it only needs the DB and cached XML, so a config save never waits for a BFS.
        public void HandleAsync(ConfigSavedEvent message)
        {
            foreach (var franchise in _franchiseRepository.All())
            {
                try
                {
                    var cached = _aniDbCache.FindByAniDbId(franchise.RootAniDbId);

                    if (cached == null)
                    {
                        continue;
                    }

                    var title = DisplayTitle(ToNode(franchise.RootAniDbId, AniDbAnimeParser.Parse(cached.GetXml())));

                    if (title != franchise.Title)
                    {
                        // Title only: a full update here could overwrite a concurrent PUT of the user settings.
                        franchise.Title = title;
                        _franchiseRepository.SetFields(franchise, f => f.Title);
                        _eventAggregator.PublishEvent(new FranchiseUpdatedEvent());
                    }
                }
                catch (Exception ex)
                {
                    _logger.Warn(ex, "Unable to refresh the title of franchise {0}", franchise.Id);
                }
            }
        }

        private Franchise ResolveLocked(IEnumerable<int> startAniDbIds, Series seed, out bool changed)
        {
            var members = Walk(startAniDbIds);
            var memberIds = members.Select(m => m.AniDbId).ToHashSet();

            // A franchise matches through an in-library member or, for members not inserted yet, through its root entry.
            var franchiseIds = new HashSet<int>();

            foreach (var aniDbId in memberIds)
            {
                var existing = _seriesService.FindByAniDbId(aniDbId);

                if (existing != null && existing.FranchiseId > 0)
                {
                    franchiseIds.Add(existing.FranchiseId);
                }
            }

            var matches = _franchiseRepository.All()
                                              .Where(f => franchiseIds.Contains(f.Id) || memberIds.Contains(f.RootAniDbId))
                                              .OrderBy(f => f.Id)
                                              .ToList();

            var (title, rootAniDbId) = PickTitle(members);

            if (matches.Count == 0)
            {
                changed = true;

                return _franchiseRepository.Insert(new Franchise
                {
                    Title = title,
                    RootAniDbId = rootAniDbId,
                    MonitorNewEntries = seed.AddOptions?.MonitorNewEntries ?? MonitorNewEntriesType.None,
                    QualityProfileId = seed.QualityProfileId,
                    RootFolderPath = seed.RootFolderPath,
                    Tags = new HashSet<int>(seed.Tags ?? new HashSet<int>())
                });
            }

            var franchise = matches[0];

            changed = matches.Count > 1;

            foreach (var merged in matches.Skip(1))
            {
                Merge(franchise, merged);
            }

            if (franchise.Title != title || franchise.RootAniDbId != rootAniDbId)
            {
                franchise.Title = title;
                franchise.RootAniDbId = rootAniDbId;
                _franchiseRepository.Update(franchise);
                changed = true;
            }

            return franchise;
        }

        private void Merge(Franchise keep, Franchise merged)
        {
            _logger.Info("Merging franchise '{0}' ({1}) into '{2}' ({3})", merged.Title, merged.Id, keep.Title, keep.Id);

            // The kept franchise adopts the folder of the merged one when it has none yet
            if (keep.Path.IsNullOrWhiteSpace() && merged.Path.IsNotNullOrWhiteSpace())
            {
                keep.Path = merged.Path;
                _franchiseRepository.SetFields(keep, f => f.Path);
            }

            foreach (var entry in _seriesService.FindByFranchiseId(merged.Id))
            {
                entry.FranchiseId = keep.Id;
                _seriesService.SetFranchiseId(entry);
            }

            // The merged franchise's custom/imported/community orders follow its entries; a user-chosen default survives when the kept franchise has none.
            var moved = _watchOrderService.MoveToFranchise(merged.Id, keep.Id);

            if (keep.DefaultWatchOrderId == null && merged.DefaultWatchOrderId.HasValue && moved.Contains(merged.DefaultWatchOrderId.Value))
            {
                keep.DefaultWatchOrderId = merged.DefaultWatchOrderId;
                _franchiseRepository.SetFields(keep, f => f.DefaultWatchOrderId);
            }

            _franchiseRepository.Delete(merged.Id);
            _eventAggregator.PublishEvent(new WatchOrdersChangedEvent(keep.Id));
        }

        // Display title (per TitleLanguage, Romaji fallback) of the earliest-started TV series/ONA/OVA entry, else of the earliest entry.
        private (string Title, int RootAniDbId) PickTitle(List<Node> members)
        {
            var ordered = members.OrderBy(n => n.Start ?? DateTime.MaxValue).ThenBy(n => n.AniDbId).ToList();
            var root = ordered.FirstOrDefault(n => FranchiseTitleFormats.Contains(n.Format)) ?? ordered.First();

            return (DisplayTitle(root), root.AniDbId);
        }

        // uncached (read-only mode): receives the uncached aids that a library or main-story-format entry points at with a Sequel or
        // Prequel edge, i.e. the ones that can change the main story chain; other uncached relatives do not matter for it.
        private List<Node> Walk(IEnumerable<int> startAniDbIds, ISet<int> libraryAniDbIds = null, bool cachedOnly = false, List<int> uncached = null)
        {
            var nodes = new Dictionary<int, Node>();
            var seen = new HashSet<int>();
            var queue = new Queue<int>();
            var missing = new HashSet<int>();
            var chainTargets = new HashSet<int>();
            var starts = startAniDbIds.ToList();

            foreach (var start in starts)
            {
                if (seen.Add(start))
                {
                    queue.Enqueue(start);
                }
            }

            while (queue.Count > 0)
            {
                var aniDbId = queue.Dequeue();
                Node node;
                List<AnimeRelation> relations;

                try
                {
                    var loaded = Load(aniDbId, libraryAniDbIds, cachedOnly);

                    if (loaded == null)
                    {
                        missing.Add(aniDbId);
                        continue;
                    }

                    (node, relations) = loaded.Value;
                }
                catch (Exception ex) when (!starts.Contains(aniDbId) && IsUnreachable(ex))
                {
                    // A missing/unreachable relative only makes the franchise incomplete; a later Recompute heals it.
                    _logger.Warn(ex, "Skipping AniDB entry {0} while building franchise", aniDbId);
                    continue;
                }

                nodes[aniDbId] = node;

                if (libraryAniDbIds?.Contains(aniDbId) == true || MainStoryFormats.Contains(node.Format))
                {
                    foreach (var relation in relations.Where(r => r.RelationType is AnimeRelationType.Sequel or AnimeRelationType.Prequel))
                    {
                        chainTargets.Add(relation.RelatedAniDbId);
                    }
                }

                foreach (var relation in relations.Where(r => MembershipRelations.Contains(r.RelationType)))
                {
                    if (seen.Count < MaxEntries && seen.Add(relation.RelatedAniDbId))
                    {
                        queue.Enqueue(relation.RelatedAniDbId);
                    }
                }
            }

            uncached?.AddRange(missing.Where(chainTargets.Contains));

            return nodes.Values.ToList();
        }

        // Any-age cache first; only entries never fetched go through the paced client. With libraryAniDbIds set (main story chain),
        // unfinished entries outside the library whose cache is older than 24 h are refetched, since their episode count can still change.
        private (Node Node, List<AnimeRelation> Relations)? Load(int aniDbId, ISet<int> libraryAniDbIds = null, bool cachedOnly = false)
        {
            var cached = _aniDbCache.FindByAniDbId(aniDbId);

            // Read-only mode (parse path): never fetch, never write relations, entries without cached XML are simply absent.
            if (cachedOnly)
            {
                if (cached == null)
                {
                    return null;
                }

                var cachedAnime = AniDbAnimeParser.Parse(cached.GetXml());

                return (ToNode(aniDbId, cachedAnime), AnimeRelationParser.FromAnime(cachedAnime));
            }

            var xml = cached == null ? _aniDb.GetAnimeXml(aniDbId) : RefreshIfUnfinished(cached, libraryAniDbIds);
            var anime = AniDbAnimeParser.Parse(xml);
            var relations = AnimeRelationParser.FromAnime(anime);

            _relationRepository.ReplaceFor(aniDbId, relations);

            return (ToNode(aniDbId, anime), relations);
        }

        private string RefreshIfUnfinished(AniDbCache cached, ISet<int> libraryAniDbIds)
        {
            var xml = cached.GetXml();

            if (libraryAniDbIds == null || libraryAniDbIds.Contains(cached.AniDbId) || cached.FetchedAt > DateTime.UtcNow.AddHours(-24))
            {
                return xml;
            }

            var cachedAnime = AniDbAnimeParser.Parse(xml);

            // Only an unfinished main story entry can still change the chain.
            if (!MainStoryFormats.Contains(AniDbSeriesMapper.MapFormat(cachedAnime.Type, null)) ||
                (cachedAnime.EndDate.HasValue && cachedAnime.EndDate.Value <= cached.FetchedAt))
            {
                return xml;
            }

            try
            {
                return _aniDb.GetAnimeXml(cached.AniDbId);
            }
            catch (Exception ex) when (IsUnreachable(ex))
            {
                _logger.Warn(ex, "Using stale AniDB data of entry {0}", cached.AniDbId);
                return xml;
            }
        }

        private static bool IsUnreachable(Exception ex)
        {
            return ex is SeriesNotFoundException || ex is AniDbException || ex is HttpException || ex is WebException || ex is HttpRequestException || ex is TimeoutException || ex is XmlException;
        }

        private static Node ToNode(int aniDbId, AniDbAnime anime)
        {
            string TitleOf(string language, AnimeTitleType type) =>
                AniDbSeriesMapper.CleanText(anime.Titles.FirstOrDefault(t => t.Type == type && t.Language == language)?.Title);

            var romaji = TitleOf("x-jat", AnimeTitleType.Main)
                         ?? AniDbSeriesMapper.CleanText(anime.Titles.FirstOrDefault(t => t.Type == AnimeTitleType.Main)?.Title);

            return new Node(aniDbId,
                AniDbSeriesMapper.MapFormat(anime.Type, null),
                anime.StartDate,
                romaji,
                TitleOf("en", AnimeTitleType.Official),
                TitleOf("ja", AnimeTitleType.Official),
                anime.EpisodeCount,
                anime.Episodes.Where(e => e.Type == (int)AniDbEpisodeType.Regular).Select(e => AniDbEpisodeNumbering.FromEpNo(e.EpNo, e.Type).Episode).DefaultIfEmpty(0).Max(),
                AnimeRelationParser.FromAnime(anime).Where(r => r.RelationType == AnimeRelationType.Sequel).Select(r => r.RelatedAniDbId).ToList());
        }

        private string DisplayTitle(Node node)
        {
            var title = AniDbSeriesMapper.GetDisplayTitle(
                new Series { AniDbId = node.AniDbId, TitleRomaji = node.Romaji, TitleEnglish = node.English, TitleNative = node.Native },
                _configService.TitleLanguage);

            return title;
        }

        private sealed record Node(int AniDbId, AnimeFormat Format, DateTime? Start, string Romaji, string English, string Native, int EpisodeCount, int HighestRegular, List<int> Sequels)
        {
            // The announced episode count, else the highest regular episode number AniDB lists.
            public int Count => EpisodeCount > 0 ? EpisodeCount : HighestRegular;
        }
    }
}
