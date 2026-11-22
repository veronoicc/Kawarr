using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml;
using NLog;
using NzbDrone.Common.Extensions;
using NzbDrone.Common.Http;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.Configuration.Events;
using NzbDrone.Core.Exceptions;
using NzbDrone.Core.Messaging.Events;
using NzbDrone.Core.MetadataSource;
using NzbDrone.Core.MetadataSource.AniDb;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.Franchises
{
    public interface IFranchiseService
    {
        Franchise GetOrCreateForSeries(Series series);
        void Recompute(int franchiseId);
        List<Series> GetMainStoryChain(int franchiseId);
        List<int> GetMemberAniDbIds(int aniDbId);
        Franchise Get(int id);
        List<Franchise> All();
        Franchise Update(Franchise franchise);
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
        private readonly Logger _logger;

        public FranchiseService(IFranchiseRepository franchiseRepository,
                                IAnimeRelationRepository relationRepository,
                                ISeriesService seriesService,
                                IAniDbHttpClient aniDb,
                                IAniDbCacheRepository aniDbCache,
                                IConfigService configService,
                                Logger logger)
        {
            _franchiseRepository = franchiseRepository;
            _relationRepository = relationRepository;
            _seriesService = seriesService;
            _aniDb = aniDb;
            _aniDbCache = aniDbCache;
            _configService = configService;
            _logger = logger;
        }

        public Franchise GetOrCreateForSeries(Series series)
        {
            var franchise = Resolve(new[] { series.AniDbId }, series);

            if (series.FranchiseId != franchise.Id)
            {
                series.FranchiseId = franchise.Id;

                // Not yet inserted (Id 0) when called from the add flow; the insert persists it.
                if (series.Id > 0)
                {
                    _seriesService.UpdateSeries(series, false, false);
                }
            }

            return franchise;
        }

        public void Recompute(int franchiseId)
        {
            var entries = _seriesService.FindByFranchiseId(franchiseId);

            if (entries.Any())
            {
                Resolve(entries.Select(s => s.AniDbId), entries.First());
            }
        }

        public List<int> GetMemberAniDbIds(int aniDbId)
        {
            return Walk(new[] { aniDbId }).Select(n => n.AniDbId).ToList();
        }

        // Entries reachable from the earliest TV/ONA entry by Sequel edges, ordered by start date.
        // ponytail: walks library entries only; a missing middle entry cuts the chain until it is added.
        public List<Series> GetMainStoryChain(int franchiseId)
        {
            var entries = _seriesService.FindByFranchiseId(franchiseId).Where(s => MainStoryFormats.Contains(s.Format)).ToList();

            var start = entries.OrderBy(StartKey).ThenBy(s => s.AniDbId).FirstOrDefault();

            if (start == null)
            {
                return new List<Series>();
            }

            var chain = new List<Series> { start };
            var queue = new Queue<Series>();
            queue.Enqueue(start);

            while (queue.Count > 0)
            {
                var current = queue.Dequeue();

                foreach (var relation in _relationRepository.FindByAniDbId(current.AniDbId) ?? new List<AnimeRelation>())
                {
                    if (relation.RelationType != AnimeRelationType.Sequel)
                    {
                        continue;
                    }

                    var next = entries.FirstOrDefault(s => s.AniDbId == relation.RelatedAniDbId);

                    if (next != null && chain.None(c => c.AniDbId == next.AniDbId))
                    {
                        chain.Add(next);
                        queue.Enqueue(next);
                    }
                }
            }

            return chain.OrderBy(StartKey).ThenBy(s => s.AniDbId).ToList();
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
            return _franchiseRepository.Update(franchise);
        }

        // Finds or creates the franchise for the BFS membership of the start entries, merging franchises that the BFS joins.
        private Franchise Resolve(IEnumerable<int> startAniDbIds, Series seed)
        {
            // ponytail: one global lock serialises franchise resolution so concurrent adds cannot create duplicate franchises; the AniDB walk runs under it, shard per franchise if that ever hurts.
            lock (ResolveLock)
            {
                return ResolveLocked(startAniDbIds, seed);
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
                    }
                }
                catch (Exception ex)
                {
                    _logger.Warn(ex, "Unable to refresh the title of franchise {0}", franchise.Id);
                }
            }
        }

        private Franchise ResolveLocked(IEnumerable<int> startAniDbIds, Series seed)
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

            foreach (var merged in matches.Skip(1))
            {
                Merge(franchise, merged);
            }

            if (franchise.Title != title || franchise.RootAniDbId != rootAniDbId)
            {
                franchise.Title = title;
                franchise.RootAniDbId = rootAniDbId;
                _franchiseRepository.Update(franchise);
            }

            return franchise;
        }

        private void Merge(Franchise keep, Franchise merged)
        {
            _logger.Info("Merging franchise '{0}' ({1}) into '{2}' ({3})", merged.Title, merged.Id, keep.Title, keep.Id);

            foreach (var entry in _seriesService.FindByFranchiseId(merged.Id))
            {
                entry.FranchiseId = keep.Id;
                _seriesService.UpdateSeries(entry, false, false);
            }

            _franchiseRepository.Delete(merged.Id);
        }

        // Display title (per TitleLanguage, Romaji fallback) of the earliest-started TV series/ONA/OVA entry, else of the earliest entry.
        private (string Title, int RootAniDbId) PickTitle(List<Node> members)
        {
            var ordered = members.OrderBy(n => n.Start ?? DateTime.MaxValue).ThenBy(n => n.AniDbId).ToList();
            var root = ordered.FirstOrDefault(n => FranchiseTitleFormats.Contains(n.Format)) ?? ordered.First();

            return (DisplayTitle(root), root.AniDbId);
        }

        private List<Node> Walk(IEnumerable<int> startAniDbIds)
        {
            var nodes = new Dictionary<int, Node>();
            var seen = new HashSet<int>();
            var queue = new Queue<int>();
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
                    (node, relations) = Load(aniDbId);
                }
                catch (Exception ex) when (!starts.Contains(aniDbId) &&
                                           (ex is SeriesNotFoundException || ex is AniDbException || ex is HttpException || ex is TimeoutException || ex is XmlException))
                {
                    // A missing/unreachable relative only makes the franchise incomplete; a later Recompute heals it.
                    _logger.Warn(ex, "Skipping AniDB entry {0} while building franchise", aniDbId);
                    continue;
                }

                nodes[aniDbId] = node;

                foreach (var relation in relations.Where(r => MembershipRelations.Contains(r.RelationType)))
                {
                    if (seen.Count < MaxEntries && seen.Add(relation.RelatedAniDbId))
                    {
                        queue.Enqueue(relation.RelatedAniDbId);
                    }
                }
            }

            return nodes.Values.ToList();
        }

        // Any-age cache first; only entries never fetched go through the paced client.
        private (Node Node, List<AnimeRelation> Relations) Load(int aniDbId)
        {
            var xml = _aniDbCache.FindByAniDbId(aniDbId)?.GetXml() ?? _aniDb.GetAnimeXml(aniDbId);
            var anime = AniDbAnimeParser.Parse(xml);
            var relations = AnimeRelationParser.FromAnime(anime);

            _relationRepository.ReplaceFor(aniDbId, relations);

            return (ToNode(aniDbId, anime), relations);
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
                TitleOf("ja", AnimeTitleType.Official));
        }

        private string DisplayTitle(Node node)
        {
            var title = AniDbSeriesMapper.GetDisplayTitle(
                new Series { AniDbId = node.AniDbId, TitleRomaji = node.Romaji, TitleEnglish = node.English, TitleNative = node.Native },
                _configService.TitleLanguage);

            return title;
        }

        private static DateTime StartKey(Series series)
        {
            return series.FirstAired ?? DateTime.MaxValue;
        }

        private sealed record Node(int AniDbId, AnimeFormat Format, DateTime? Start, string Romaji, string English, string Native);
    }
}
