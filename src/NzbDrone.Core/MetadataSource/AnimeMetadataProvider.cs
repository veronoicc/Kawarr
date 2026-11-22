using System;
using System.Collections.Generic;
using System.Linq;
using NLog;
using NzbDrone.Common.Disk;
using NzbDrone.Common.Extensions;
using NzbDrone.Common.Http;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.Exceptions;
using NzbDrone.Core.Franchises;
using NzbDrone.Core.MetadataSource.AniDb;
using NzbDrone.Core.MetadataSource.AniList;
using NzbDrone.Core.MetadataSource.Mappings;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.MetadataSource
{
    // AniDB (cache-aware, paced) + AniList enrichment + Anime-Lists/Fribb id mappings.
    public class AnimeMetadataProvider : IProvideSeriesInfo, ISearchForNewSeries
    {
        private const int SearchLimit = 25;

        private readonly IAniDbHttpClient _aniDb;
        private readonly IAniListClient _aniList;
        private readonly IAnimeMappingService _mappings;
        private readonly IAniDbTitlesService _titles;
        private readonly IAnimeRelationRepository _relations;
        private readonly ISeriesService _seriesService;
        private readonly IConfigService _configService;
        private readonly Logger _logger;

        public AnimeMetadataProvider(IAniDbHttpClient aniDb,
                                     IAniListClient aniList,
                                     IAnimeMappingService mappings,
                                     IAniDbTitlesService titles,
                                     IAnimeRelationRepository relations,
                                     ISeriesService seriesService,
                                     IConfigService configService,
                                     Logger logger)
        {
            _aniDb = aniDb;
            _aniList = aniList;
            _mappings = mappings;
            _titles = titles;
            _relations = relations;
            _seriesService = seriesService;
            _configService = configService;
            _logger = logger;
        }

        public Tuple<Series, List<Episode>> GetSeriesInfo(int aniDbId)
        {
            if (aniDbId <= 0)
            {
                throw new SeriesNotFoundException(aniDbId, "Invalid AniDB id {0}", aniDbId);
            }

            var anime = AniDbAnimeParser.Parse(_aniDb.GetAnimeXml(aniDbId));
            var mapping = _mappings.FindByAniDbId(aniDbId);
            var aniList = GetAniListMedia(mapping?.AniListId);

            _relations.ReplaceFor(aniDbId, AnimeRelationParser.FromAnime(anime));

            var (series, episodes) = AniDbSeriesMapper.Map(anime, aniList, mapping, _configService.TitleLanguage);

            return new Tuple<Series, List<Episode>>(series, episodes);
        }

        private static int MatchRank(string cleanTitle, string cleanTerm)
        {
            if (cleanTitle == cleanTerm)
            {
                return 0;
            }

            return cleanTitle.StartsWith(cleanTerm, StringComparison.Ordinal) ? 1 : 2;
        }

        public List<Series> SearchForNewSeries(string term)
        {
            if (term.IsPathValid(PathValidationType.AnyOs))
            {
                throw new InvalidSearchTermException("Invalid search term '{0}'", term);
            }

            term = term.Trim();

            var separator = term.IndexOf(':');

            if (separator > 0)
            {
                var prefix = term[..separator].ToLowerInvariant();
                var value = term[(separator + 1)..].Trim();

                if (TryResolvePrefix(prefix, value, out var aniDbIds))
                {
                    return BuildResults(aniDbIds);
                }
            }

            // _titles.Search returns the best matching title per entry; order exact > prefix > contains, then by SearchSeriesComparer.
            var found = _titles.Search(term, SearchLimit);
            var clean = term.CleanSeriesTitle();
            var rank = found.GroupBy(t => t.AniDbId).ToDictionary(g => g.Key, g => g.Min(t => MatchRank(t.CleanTitle ?? t.Title.CleanSeriesTitle(), clean)));
            var results = BuildResults(found.Select(t => t.AniDbId).Distinct().ToList());
            var comparer = new SearchSeriesComparer(term);

            return results.OrderBy(s => rank.GetValueOrDefault(s.AniDbId, 2)).ThenBy(s => s, comparer).ToList();
        }

        public List<Series> SearchForNewSeriesByAniDbId(int aniDbId)
        {
            return aniDbId > 0 ? BuildResults(new List<int> { aniDbId }) : new List<Series>();
        }

        public List<Series> SearchForNewSeriesByImdbId(string imdbId)
        {
            var normalized = Parser.Parser.NormalizeImdbId(imdbId);

            if (normalized == null)
            {
                _logger.Warn("IMDB ID {0} is not valid", imdbId);

                return new List<Series>();
            }

            return SearchForNewSeries($"imdb:{normalized}");
        }

        public List<Series> SearchForNewSeriesByAniListId(int aniListId)
        {
            return SearchForNewSeries($"anilist:{aniListId}");
        }

        public List<Series> SearchForNewSeriesByTmdbId(int tmdbId)
        {
            return SearchForNewSeries($"tmdb:{tmdbId}");
        }

        public List<Series> SearchForNewSeriesByMyAnimeListId(int malId)
        {
            return SearchForNewSeries($"mal:{malId}");
        }

        // anidb:/anilist:/mal:/tvdb:/tmdb:/imdb: resolve through the id mappings; unknown prefixes fall through to a title search.
        private bool TryResolvePrefix(string prefix, string value, out List<int> aniDbIds)
        {
            aniDbIds = new List<int>();

            switch (prefix)
            {
                case "anidb":
                case "aid":
                    AddIfPositive(aniDbIds, value, id => id);
                    return true;
                case "anilist":
                    AddIfPositive(aniDbIds, value, id => _mappings.FindByAniListId(id)?.AniDbId);
                    return true;
                case "mal":
                    AddIfPositive(aniDbIds, value, id => _mappings.FindByMalId(id)?.AniDbId);
                    return true;
                case "tvdb":
                case "tvdbid":
                    AddIfPositive(aniDbIds, value, id => _mappings.FindByTvdbId(id).Select(m => m.AniDbId));
                    return true;
                case "tmdb":
                    AddIfPositive(aniDbIds, value, id => _mappings.FindByTmdbTvId(id).Select(m => m.AniDbId));
                    return true;
                case "imdb":
                    var imdbId = Parser.Parser.NormalizeImdbId(value);

                    if (imdbId != null)
                    {
                        var mapping = _mappings.FindByImdbId(imdbId);

                        if (mapping != null)
                        {
                            aniDbIds.Add(mapping.AniDbId);
                        }
                    }

                    return true;
                default:
                    return false;
            }
        }

        private static void AddIfPositive(List<int> target, string value, Func<int, int?> resolve)
        {
            if (int.TryParse(value, out var id) && id > 0 && resolve(id) is { } aniDbId)
            {
                target.Add(aniDbId);
            }
        }

        private static void AddIfPositive(List<int> target, string value, Func<int, IEnumerable<int>> resolve)
        {
            if (int.TryParse(value, out var id) && id > 0)
            {
                target.AddRange(resolve(id));
            }
        }

        private List<Series> BuildResults(List<int> aniDbIds)
        {
            aniDbIds = aniDbIds.Distinct().ToList();

            var mappings = aniDbIds.ToDictionary(id => id, id => _mappings.FindByAniDbId(id));
            var media = GetAniListBatch(mappings.Values.Where(m => m?.AniListId != null).Select(m => m.AniListId.Value).Distinct().ToList());
            var pref = _configService.TitleLanguage;

            var results = new List<Series>();

            foreach (var aniDbId in aniDbIds)
            {
                var existing = _seriesService.FindByAniDbId(aniDbId);

                if (existing != null)
                {
                    results.Add(existing);
                    continue;
                }

                var mapping = mappings[aniDbId];
                var aniList = mapping?.AniListId != null ? media.GetValueOrDefault(mapping.AniListId.Value) : null;
                var titles = _titles.GetTitles(aniDbId);

                try
                {
                    if (titles.Count == 0)
                    {
                        // Titles dump not loaded yet (or aid missing from it): fall back to the full AniDB entry.
                        results.Add(GetSeriesInfo(aniDbId).Item1);
                    }
                    else
                    {
                        results.Add(AniDbSeriesMapper.MapSearchResult(aniDbId, titles, mapping, aniList, pref));
                    }
                }
                catch (Exception ex) when (ex is SeriesNotFoundException || ex is AniDbException || ex is HttpException || ex is TimeoutException)
                {
                    // A lookup must never fail the whole search: skip results that AniDB cannot provide (not found, banned, down).
                    _logger.Warn(ex, "Skipping AniDB entry {0} in search results", aniDbId);
                }
            }

            return results;
        }

        // AniList only enriches; an outage or rate limit must never block AniDB data.
        private AniListMedia GetAniListMedia(int? aniListId)
        {
            if (aniListId == null)
            {
                return null;
            }

            try
            {
                return _aniList.GetMedia(aniListId.Value);
            }
            catch (Exception ex)
            {
                _logger.Warn(ex, "Unable to get AniList media {0}, continuing without it", aniListId);

                return null;
            }
        }

        private Dictionary<int, AniListMedia> GetAniListBatch(List<int> aniListIds)
        {
            if (aniListIds.Count == 0)
            {
                return new Dictionary<int, AniListMedia>();
            }

            try
            {
                return _aniList.GetMediaBatch(aniListIds).GroupBy(m => m.Id).ToDictionary(g => g.Key, g => g.First());
            }
            catch (Exception ex)
            {
                _logger.Warn(ex, "Unable to get AniList media for search results, continuing without covers");

                return new Dictionary<int, AniListMedia>();
            }
        }
    }
}
