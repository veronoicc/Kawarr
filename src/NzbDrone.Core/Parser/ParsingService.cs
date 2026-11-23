using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NLog;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.IndexerSearch.Definitions;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.Parser
{
    public interface IParsingService
    {
        Series GetSeries(string title);
        FindSeriesResult GetSeriesMatch(string title);
        RemoteEpisode Map(ParsedEpisodeInfo parsedEpisodeInfo, int tvdbId, string imdbId, SearchCriteriaBase searchCriteria = null);
        RemoteEpisode Map(ParsedEpisodeInfo parsedEpisodeInfo, Series series, GrabResolutionMode mode);
        RemoteEpisode Map(ParsedEpisodeInfo parsedEpisodeInfo, int seriesId, IEnumerable<int> episodeIds);
        List<Episode> GetEpisodes(ParsedEpisodeInfo parsedEpisodeInfo, Series series, SearchCriteriaBase searchCriteria = null);
        FranchiseResolution ResolveEpisodes(ParsedEpisodeInfo parsedEpisodeInfo, Series series, SearchCriteriaBase searchCriteria = null, bool restrictToEntry = false);
        FranchiseResolution ResolveGrabbedEpisodes(ParsedEpisodeInfo parsedEpisodeInfo, Series series, GrabResolutionMode mode);
        FranchiseResolution ResolveBatchFileEpisodes(ParsedEpisodeInfo parsedEpisodeInfo, Series series);
        ParsedEpisodeInfo ParseSpecialEpisodeTitle(ParsedEpisodeInfo parsedEpisodeInfo, string releaseTitle, int tvdbId, string imdbId, SearchCriteriaBase searchCriteria = null);
        ParsedEpisodeInfo ParseSpecialEpisodeTitle(ParsedEpisodeInfo parsedEpisodeInfo, string releaseTitle, Series series);
        ParsedEpisodeInfo ParseTitle(string title);
        ParsedEpisodeInfo ParsePath(string path);
    }

    public class ParsingService : IParsingService
    {
        private readonly IEpisodeService _episodeService;
        private readonly ISeriesService _seriesService;
        private readonly IAnimeTitleIndex _titleIndex;
        private readonly ILibraryAwareParser _libraryAwareParser;
        private readonly IFranchiseEpisodeResolver _franchiseEpisodeResolver;
        private readonly Logger _logger;

        public ParsingService(IEpisodeService episodeService,
                              ISeriesService seriesService,
                              IAnimeTitleIndex titleIndex,
                              ILibraryAwareParser libraryAwareParser,
                              IFranchiseEpisodeResolver franchiseEpisodeResolver,
                              Logger logger)
        {
            _episodeService = episodeService;
            _seriesService = seriesService;
            _titleIndex = titleIndex;
            _libraryAwareParser = libraryAwareParser;
            _franchiseEpisodeResolver = franchiseEpisodeResolver;
            _logger = logger;
        }

        public Series GetSeries(string title)
        {
            return GetSeriesMatch(title).Series;
        }

        // Library aliases decide title and numbers first, the regex table is the fallback for everything not in the library.
        public ParsedEpisodeInfo ParseTitle(string title)
        {
            return _libraryAwareParser.ParseWithLibrary(title) ?? Parser.ParseTitle(title);
        }

        // The file name alone against the library, then the regex path parser (it narrows a folder range to the file's own number),
        // then the series of the folder's library match with numbers taken from the file name only.
        public ParsedEpisodeInfo ParsePath(string path)
        {
            var fileName = Path.GetFileName(path);
            var folderName = Path.GetFileName(Path.GetDirectoryName(path));

            var info = _libraryAwareParser.ParseWithLibrary(fileName);

            if (info != null)
            {
                return info;
            }

            info = Parser.ParsePath(path);

            var regexHasNumbers = info != null && (info.AbsoluteEpisodeNumbers.Any() || info.EpisodeNumbers.Any() || info.FullSeason);
            var regexTitleKnown = info != null && info.SeriesTitle.IsNotNullOrWhiteSpace() && _titleIndex.FindByTitle(info.SeriesTitle.CleanSeriesTitle())?.Any() == true;

            if (regexTitleKnown)
            {
                return info;
            }

            if (folderName.IsNullOrWhiteSpace())
            {
                return info;
            }

            var folderInfo = _libraryAwareParser.ParseWithLibrary(folderName);

            if (folderInfo == null)
            {
                return info;
            }

            var stem = System.Text.RegularExpressions.Regex.Replace(Path.GetFileNameWithoutExtension(fileName), @"[\[\(][^\]\)]*[\]\)]", " ").Trim();
            var fileInfo = _libraryAwareParser.ParseWithLibrary($"{folderInfo.SeriesTitle} - {stem}");

            if (fileInfo != null && (fileInfo.AbsoluteEpisodeNumbers.Any() || fileInfo.EpisodeNumbers.Any()))
            {
                return fileInfo;
            }

            // The regex numbers stand when it found any, only its unknown title is replaced by the folder's library series
            if (regexHasNumbers)
            {
                info.SeriesTitle = folderInfo.SeriesTitle;
                info.SeriesTitleInfo = folderInfo.SeriesTitleInfo;

                return info;
            }

            // A folder that names no episode numbers (whole entry) can stand for a file that names none either
            return folderInfo.AbsoluteEpisodeNumbers.Any() || folderInfo.EpisodeNumbers.Any() ? info : folderInfo;
        }

        public FindSeriesResult GetSeriesMatch(string title)
        {
            var ambiguousSeries = new List<Series>();
            var result = FindSeriesByTitle(title, ambiguousSeries);

            if (result.Series == null && ambiguousSeries.Any())
            {
                _logger.Debug("Title {0} matches multiple series: {1}", title, string.Join(", ", ambiguousSeries));
                result.AmbiguousSeries = ambiguousSeries;
            }

            return result;
        }

        private FindSeriesResult FindSeriesByTitle(string title, List<Series> ambiguousSeries)
        {
            var parsedEpisodeInfo = ParseTitle(title);

            if (parsedEpisodeInfo == null)
            {
                return CreateResult(SelectTitleMatch(FindByCleanTitle(title), title, ambiguousSeries), SeriesMatchType.Title);
            }

            var series = SelectTitleMatch(FindByCleanTitle(parsedEpisodeInfo.SeriesTitle), parsedEpisodeInfo.SeriesTitle, ambiguousSeries);

            if (series == null && parsedEpisodeInfo.SeriesTitleInfo.AllTitles != null)
            {
                series = GetSeriesByAllTitles(parsedEpisodeInfo, ambiguousSeries);
            }

            if (series == null)
            {
                series = SelectTitleMatch(FindByFranchiseTitle(parsedEpisodeInfo.SeriesTitle), parsedEpisodeInfo.SeriesTitle, ambiguousSeries);
            }

            if (series == null)
            {
                series = SelectTitleMatch(_seriesService.FindAllByTitle(parsedEpisodeInfo.SeriesTitleInfo.TitleWithoutYear, parsedEpisodeInfo.SeriesTitleInfo.Year), parsedEpisodeInfo.SeriesTitle, ambiguousSeries);
            }

            return CreateResult(series, SeriesMatchType.Title);
        }

        private static FindSeriesResult CreateResult(Series series, SeriesMatchType matchType)
        {
            return new FindSeriesResult(series, series == null ? SeriesMatchType.Unknown : matchType);
        }

        private Series GetSeriesByAllTitles(ParsedEpisodeInfo parsedEpisodeInfo, List<Series> ambiguousSeries)
        {
            var year = parsedEpisodeInfo.SeriesTitleInfo.Year;
            Series foundSeries = null;

            // Match each title individually, they must all resolve to the same series
            foreach (var title in parsedEpisodeInfo.SeriesTitleInfo.AllTitles)
            {
                Series series;

                if (year > 0)
                {
                    series = SelectTitleMatch(_seriesService.FindAllByTitle(title, year), title, ambiguousSeries);

                    // Fall back to title + year being part of the title, this will allow
                    // matching series with the same name that include the year in the title.
                    if (series == null)
                    {
                        series = SelectTitleMatch(_seriesService.FindAllByTitle($"{title} {year}"), title, ambiguousSeries);
                    }
                }
                else
                {
                    series = SelectTitleMatch(FindByCleanTitle(title), title, ambiguousSeries);
                }

                if (series == null)
                {
                    _logger.Trace("Title {0} not matching any series.", title);
                    continue;
                }

                if (foundSeries != null && series.Id != foundSeries.Id)
                {
                    _logger.Trace("Title {0} both matches series {1} and {2}, no series selected.", parsedEpisodeInfo.SeriesTitle, foundSeries, series);
                    return null;
                }

                foundSeries = series;
            }

            return foundSeries;
        }

        public RemoteEpisode Map(ParsedEpisodeInfo parsedEpisodeInfo, int tvdbId, string imdbId, SearchCriteriaBase searchCriteria = null)
        {
            return Map(parsedEpisodeInfo, tvdbId, imdbId, null, searchCriteria);
        }

        public RemoteEpisode Map(ParsedEpisodeInfo parsedEpisodeInfo, Series series, GrabResolutionMode mode)
        {
            return Map(parsedEpisodeInfo, 0, null, series, null, mode);
        }

        public RemoteEpisode Map(ParsedEpisodeInfo parsedEpisodeInfo, int seriesId, IEnumerable<int> episodeIds)
        {
            return new RemoteEpisode
                   {
                       ParsedEpisodeInfo = parsedEpisodeInfo,
                       Series = _seriesService.GetSeries(seriesId),
                       Episodes = _episodeService.GetEpisodes(episodeIds)
                   };
        }

        private RemoteEpisode Map(ParsedEpisodeInfo parsedEpisodeInfo, int tvdbId, string imdbId, Series series, SearchCriteriaBase searchCriteria, GrabResolutionMode? grabMode = null)
        {
            int? seasonNumber = parsedEpisodeInfo.SeasonNumbers.Any() ? parsedEpisodeInfo.SeasonNumbers.First() : null;

            var remoteEpisode = new RemoteEpisode
            {
                ParsedEpisodeInfo = parsedEpisodeInfo,
                MappedSeasonNumber = seasonNumber
            };

            if (series == null)
            {
                var seriesMatch = FindSeries(parsedEpisodeInfo, tvdbId, imdbId, searchCriteria);

                if (seriesMatch != null)
                {
                    series = seriesMatch.Series;
                    remoteEpisode.SeriesMatchType = seriesMatch.MatchType;
                    remoteEpisode.AmbiguousSeries = seriesMatch.AmbiguousSeries;
                }
            }

            if (series != null)
            {
                remoteEpisode.Series = series;

                if (seasonNumber.HasValue)
                {
                    // The grab-derived re-resolutions restrict to the grabbed entry, the grab itself resolves unrestricted
                    var resolution = Resolve(series, parsedEpisodeInfo, seasonNumber.Value, searchCriteria, grabMode.HasValue, grabMode);

                    remoteEpisode.Series = resolution.Entry;
                    remoteEpisode.Episodes = resolution.Episodes;

                    // Decided once at grab time: explicit only when the search short-circuit supplied the series (the input series is the searched entry)
                    remoteEpisode.ResolutionMode = grabMode ??
                        (searchCriteria != null && series.Id == searchCriteria.Series.Id ? GrabResolutionMode.Explicit : GrabResolutionMode.Title);
                    remoteEpisode.MissingSiblingAniDbId = resolution.MissingSiblingAniDbId;
                    remoteEpisode.MissingSiblingTitle = resolution.MissingSiblingTitle;
                }
            }

            remoteEpisode.Languages = parsedEpisodeInfo.Languages;

            if (remoteEpisode.Episodes == null)
            {
                remoteEpisode.Episodes = new List<Episode>();
            }

            if (searchCriteria != null)
            {
                var requestedEpisodes = searchCriteria.Episodes.ToDictionaryIgnoreDuplicates(v => v.Id);
                remoteEpisode.EpisodeRequested = remoteEpisode.Episodes.Any(v => requestedEpisodes.ContainsKey(v.Id));
            }

            return remoteEpisode;
        }

        public List<Episode> GetEpisodes(ParsedEpisodeInfo parsedEpisodeInfo, Series series, SearchCriteriaBase searchCriteria = null)
        {
            // Import maps a file into the entry it was matched to; other entries of the franchise are P6.3's per-file resolution
            return ResolveEpisodes(parsedEpisodeInfo, series, searchCriteria, true).Episodes;
        }

        public FranchiseResolution ResolveEpisodes(ParsedEpisodeInfo parsedEpisodeInfo, Series series, SearchCriteriaBase searchCriteria = null, bool restrictToEntry = false)
        {
            return ResolveEpisodes(parsedEpisodeInfo, series, searchCriteria, restrictToEntry, null);
        }

        public FranchiseResolution ResolveGrabbedEpisodes(ParsedEpisodeInfo parsedEpisodeInfo, Series series, GrabResolutionMode mode)
        {
            return ResolveEpisodes(parsedEpisodeInfo, series, null, true, mode);
        }

        // One file of a download that spans several entries: its numbers resolve from the title across the franchise, the file lands in whichever entry owns them.
        public FranchiseResolution ResolveBatchFileEpisodes(ParsedEpisodeInfo parsedEpisodeInfo, Series series)
        {
            return ResolveEpisodes(parsedEpisodeInfo, series, null, false, GrabResolutionMode.Title);
        }

        private FranchiseResolution ResolveEpisodes(ParsedEpisodeInfo parsedEpisodeInfo, Series series, SearchCriteriaBase searchCriteria, bool restrictToEntry, GrabResolutionMode? mode)
        {
            if (parsedEpisodeInfo.SeasonNumbers.Empty())
            {
                return new FranchiseResolution { Entry = series };
            }

            return Resolve(series, parsedEpisodeInfo, parsedEpisodeInfo.SeasonNumbers.First(), searchCriteria, restrictToEntry, mode);
        }

        public ParsedEpisodeInfo ParseSpecialEpisodeTitle(ParsedEpisodeInfo parsedEpisodeInfo, string releaseTitle, int tvdbId, string imdbId, SearchCriteriaBase searchCriteria = null)
        {
            if (searchCriteria != null)
            {
                if (tvdbId != 0 && tvdbId == searchCriteria.Series.TvdbId)
                {
                    return ParseSpecialEpisodeTitle(parsedEpisodeInfo, releaseTitle, searchCriteria.Series);
                }

                if (imdbId.IsNotNullOrWhiteSpace() && imdbId.Equals(searchCriteria.Series.ImdbId, StringComparison.Ordinal))
                {
                    return ParseSpecialEpisodeTitle(parsedEpisodeInfo, releaseTitle, searchCriteria.Series);
                }
            }

            var series = GetSeries(releaseTitle);

            if (series == null)
            {
                series = _seriesService.FindByTitleInexact(releaseTitle);
            }

            if (series == null && tvdbId > 0)
            {
                series = _seriesService.FindByTvdbId(tvdbId);
            }

            if (series == null && imdbId.IsNotNullOrWhiteSpace())
            {
                series = FindSeriesByImdbId(imdbId, parsedEpisodeInfo?.SeriesTitle);
            }

            if (series == null)
            {
                _logger.Debug("No matching series {0}", releaseTitle);
                return null;
            }

            return ParseSpecialEpisodeTitle(parsedEpisodeInfo, releaseTitle, series);
        }

        private List<Episode> GetMultiSeasonEpisodes(ParsedEpisodeInfo parsedEpisodeInfo, Series series)
        {
            var seriesEpisodes = _episodeService.GetEpisodeBySeries(series.Id);

            return seriesEpisodes.Where(e => parsedEpisodeInfo.SeasonNumbers.Contains(e.SeasonNumber)).DistinctBy(e => e.Id).ToList();
        }

        public ParsedEpisodeInfo ParseSpecialEpisodeTitle(ParsedEpisodeInfo parsedEpisodeInfo, string releaseTitle, Series series)
        {
            // find special episode in series season 0
            var episode = _episodeService.FindEpisodeByTitle(series.Id, 0, releaseTitle);

            if (episode != null)
            {
                // create parsed info from tv episode
                var info = new ParsedEpisodeInfo
                {
                    ReleaseTitle = releaseTitle,
                    SeriesTitle = series.Title,
                    SeriesTitleInfo = new SeriesTitleInfo
                        {
                            Title = series.Title
                        },
                    SeasonNumbers = [episode.SeasonNumber],
                    EpisodeNumbers = new int[1] { episode.EpisodeNumber },
                    FullSeason = false,
                    Quality = QualityParser.ParseQuality(releaseTitle),
                    ReleaseGroup = ReleaseGroupParser.ParseReleaseGroup(releaseTitle),
                    Languages = LanguageParser.ParseLanguages(releaseTitle),
                    Special = true
                };

                _logger.Debug("Found special episode {0} for title '{1}'", info, releaseTitle);
                return info;
            }

            return null;
        }

        // The release spells another entry of the same franchise exactly ("Title." for a search of "Title"): the entry search must not claim it.
        private bool NamesSiblingEntry(Series searched, string rawTitle)
        {
            if (searched.FranchiseId <= 0 || rawTitle.IsNullOrWhiteSpace())
            {
                return false;
            }

            var matches = FindByCleanTitle(rawTitle);

            if (matches == null || matches.Count < 2 || matches.Any(m => m.FranchiseId != searched.FranchiseId) || matches.All(m => m.Id != searched.Id))
            {
                return false;
            }

            var preferred = PreferRawTitleMatch(matches, rawTitle);

            return preferred.Count == 1 && preferred[0].Id != searched.Id;
        }

        private FindSeriesResult FindSeries(ParsedEpisodeInfo parsedEpisodeInfo, int tvdbId, string imdbId, SearchCriteriaBase searchCriteria)
        {
            Series series;

            if (searchCriteria != null && !NamesSiblingEntry(searchCriteria.Series, parsedEpisodeInfo.SeriesTitle))
            {
                if (searchCriteria.Series.CleanOriginalTitle.IsNotNullOrWhiteSpace() &&
                    searchCriteria.Series.CleanOriginalTitle == parsedEpisodeInfo.SeriesTitle.CleanSeriesTitle())
                {
                    return new FindSeriesResult(searchCriteria.Series, SeriesMatchType.Title);
                }

                if (searchCriteria.Series.CleanTitle == parsedEpisodeInfo.SeriesTitle.CleanSeriesTitle())
                {
                    return new FindSeriesResult(searchCriteria.Series, SeriesMatchType.Title);
                }

                if (tvdbId > 0 && tvdbId == searchCriteria.Series.TvdbId)
                {
                    _logger.ForDebugEvent()
                           .Message("Found matching series by TVDB ID {0}, an alias may be needed for: {1}", tvdbId, parsedEpisodeInfo.SeriesTitle)
                           .Property("TvdbId", tvdbId)
                           .Property("ParsedEpisodeInfo", parsedEpisodeInfo)
                           .Log();

                    return new FindSeriesResult(searchCriteria.Series, SeriesMatchType.Id);
                }

                if (imdbId.IsNotNullOrWhiteSpace() && imdbId.Equals(searchCriteria.Series.ImdbId, StringComparison.Ordinal) && tvdbId <= 0)
                {
                    _logger.ForDebugEvent()
                           .Message("Found matching series by IMDb ID {0}, an alias may be needed for: {1}", imdbId, parsedEpisodeInfo.SeriesTitle)
                           .Property("ImdbId", imdbId)
                           .Property("ParsedEpisodeInfo", parsedEpisodeInfo)
                           .Log();

                    return new FindSeriesResult(searchCriteria.Series, SeriesMatchType.Id);
                }
            }

            var ambiguousSeries = new List<Series>();
            var matchType = SeriesMatchType.Unknown;
            series = SelectTitleMatch(FindByCleanTitle(parsedEpisodeInfo.SeriesTitle), parsedEpisodeInfo.SeriesTitle, ambiguousSeries);

            if (series != null)
            {
                matchType = SeriesMatchType.Title;
            }

            if (series == null && parsedEpisodeInfo.SeriesTitleInfo.AllTitles != null)
            {
                series = GetSeriesByAllTitles(parsedEpisodeInfo, ambiguousSeries);
                matchType = SeriesMatchType.Title;
            }

            if (series == null)
            {
                series = SelectTitleMatch(FindByFranchiseTitle(parsedEpisodeInfo.SeriesTitle), parsedEpisodeInfo.SeriesTitle, ambiguousSeries);

                if (series != null)
                {
                    matchType = SeriesMatchType.Title;
                }
            }

            if (series == null && parsedEpisodeInfo.SeriesTitleInfo.Year > 0)
            {
                series = SelectTitleMatch(_seriesService.FindAllByTitle(parsedEpisodeInfo.SeriesTitleInfo.TitleWithoutYear, parsedEpisodeInfo.SeriesTitleInfo.Year), parsedEpisodeInfo.SeriesTitle, ambiguousSeries);
                matchType = SeriesMatchType.Title;
            }

            if (series == null && tvdbId > 0)
            {
                series = _seriesService.FindByTvdbId(tvdbId);

                if (series != null)
                {
                    _logger.ForDebugEvent()
                           .Message("Found matching series by TVDB ID {0}, an alias may be needed for: {1}", tvdbId, parsedEpisodeInfo.SeriesTitle)
                           .Property("TvdbId", tvdbId)
                           .Property("ParsedEpisodeInfo", parsedEpisodeInfo)
                           .Log();

                    matchType = SeriesMatchType.Id;
                }
            }

            if (series == null && imdbId.IsNotNullOrWhiteSpace() && tvdbId <= 0)
            {
                series = FindSeriesByImdbId(imdbId, parsedEpisodeInfo?.SeriesTitle, ambiguousSeries);

                if (series != null)
                {
                    _logger.ForDebugEvent()
                           .Message("Found matching series by IMDb ID {0}, an alias may be needed for: {1}", imdbId, parsedEpisodeInfo.SeriesTitle)
                           .Property("ImdbId", imdbId)
                           .Property("ParsedEpisodeInfo", parsedEpisodeInfo)
                           .Log();

                    matchType = SeriesMatchType.Id;
                }
            }

            if (series == null && ambiguousSeries.Any())
            {
                _logger.Debug("Unable to select a series for {0}, matches multiple series: {1}", parsedEpisodeInfo.SeriesTitle, string.Join(", ", ambiguousSeries));
                return new FindSeriesResult(null, SeriesMatchType.Unknown) { AmbiguousSeries = ambiguousSeries };
            }

            if (series == null)
            {
                _logger.Debug("No matching series {0}", parsedEpisodeInfo.SeriesTitle);
                return null;
            }

            return new FindSeriesResult(series, matchType);
        }

        private Series FindSeriesByImdbId(string imdbId, string seriesTitle, List<Series> ambiguousSeries = null)
        {
            return SelectSeries(_seriesService.FindByImdbId(imdbId), seriesTitle, ambiguousSeries);
        }

        private Series SelectSeries(List<Series> matches, string seriesTitle, List<Series> ambiguousSeries)
        {
            if (matches.Count <= 1)
            {
                return matches.FirstOrDefault();
            }

            var cleanTitle = seriesTitle?.CleanSeriesTitle();

            if (cleanTitle.IsNotNullOrWhiteSpace())
            {
                var titleMatches = matches.Where(s => s.CleanTitle == cleanTitle || s.CleanOriginalTitle == cleanTitle).ToList();

                if (titleMatches.Count == 1)
                {
                    return titleMatches.First();
                }
            }

            _logger.Debug("ID matches multiple series ({0}), unable to select one for '{1}'", string.Join(", ", matches), seriesTitle);

            AddAmbiguousSeries(matches, ambiguousSeries);

            return null;
        }

        private List<Series> FindByFranchiseTitle(string title)
        {
            return FindSeriesByIds(_titleIndex.FindByFranchiseTitle(title.CleanSeriesTitle()));
        }

        private List<Series> FindByCleanTitle(string title)
        {
            var matches = _seriesService.FindAllByTitle(title);

            if (matches is { Count: > 0 })
            {
                return matches;
            }

            return FindSeriesByIds(_titleIndex.FindByTitle(title.CleanSeriesTitle()));
        }

        private List<Series> FindSeriesByIds(List<int> ids)
        {
            if (ids == null || ids.Count == 0)
            {
                return new List<Series>();
            }

            return _seriesService.FindSeries(ids) ?? new List<Series>();
        }

        // Entries whose titles differ only in punctuation ("Title" and "Title.") share one cleaned title; when the parsed title spells
        // exactly one entry's raw alias (any title language, punctuation kept, case-insensitive, whitespace-normalized) that entry is the
        // match. This keys on the aliases, not the display title, so it holds for every TitleLanguage and title override.
        private static List<Series> PreferRawTitleMatch(List<Series> matches, string rawTitle)
        {
            if (matches == null || matches.Count < 2 || rawTitle.IsNullOrWhiteSpace())
            {
                return matches;
            }

            var key = rawTitle.CleanSeriesTitle();
            var normalized = NormalizeRawTitle(rawTitle);
            var aliases = matches.ToDictionary(m => m, m => RawAliases(m).Where(a => a.CleanSeriesTitle() == key).ToList());

            // Only entries that all reach the title through the same cleaned alias are tied
            if (key.IsNullOrWhiteSpace() || aliases.Values.Any(a => a.Count == 0))
            {
                return matches;
            }

            var exact = matches.Where(m => aliases[m].Any(a => string.Equals(NormalizeRawTitle(a), normalized, StringComparison.OrdinalIgnoreCase))).ToList();

            return exact.Count == 1 ? exact : matches;
        }

        private static string NormalizeRawTitle(string title)
        {
            return System.Text.RegularExpressions.Regex.Replace(title.Trim(), @"\s+", " ");
        }

        private static IEnumerable<string> RawAliases(Series series)
        {
            return new[] { series.Title, series.OriginalTitle, series.TitleRomaji, series.TitleEnglish, series.TitleNative }
                .Concat(series.Titles?.Select(t => t.Title) ?? Enumerable.Empty<string>())
                .Where(t => t.IsNotNullOrWhiteSpace());
        }

        private Series SelectTitleMatch(List<Series> titleMatches, string rawTitle, List<Series> ambiguousSeries)
        {
            titleMatches = PreferRawTitleMatch(titleMatches, rawTitle);

            if (titleMatches.Count == 1)
            {
                return titleMatches.First();
            }

            var franchiseEntry = SelectFranchiseEntry(titleMatches);

            if (franchiseEntry != null)
            {
                return franchiseEntry;
            }

            AddAmbiguousSeries(titleMatches, ambiguousSeries);

            return null;
        }

        // Entries of one franchise often share a title ("Title" and "Title." for two cours): the franchise resolver sorts the numbers
        // out, so the first main story entry stands for all of them instead of the title being ambiguous.
        private Series SelectFranchiseEntry(List<Series> matches)
        {
            if (matches.Count < 2 || matches[0].FranchiseId <= 0 || matches.Any(m => m.FranchiseId != matches[0].FranchiseId))
            {
                return null;
            }

            // Only entries of the franchise's main story can stand for each other; a side story or alternative version sharing the alias stays ambiguous
            var chain = _titleIndex.GetMainStoryChain(matches[0].FranchiseId);

            if (chain == null || matches.Any(m => chain.All(c => c.SeriesId != m.Id)))
            {
                return null;
            }

            return chain.Select(c => matches.FirstOrDefault(m => m.Id == c.SeriesId)).First(m => m != null);
        }

        private static void AddAmbiguousSeries(List<Series> matches, List<Series> ambiguousSeries)
        {
            ambiguousSeries?.AddRange(matches.Where(s => ambiguousSeries.All(a => a.Id != s.Id)));
        }

        private FranchiseResolution Resolve(Series series, ParsedEpisodeInfo parsedEpisodeInfo, int mappedSeasonNumber, SearchCriteriaBase searchCriteria, bool restrictToEntry, GrabResolutionMode? mode = null)
        {
            if (parsedEpisodeInfo.FullSeason)
            {
                if (parsedEpisodeInfo.IsMultiSeason)
                {
                    return new FranchiseResolution { Entry = series, Episodes = GetMultiSeasonEpisodes(parsedEpisodeInfo, series) };
                }

                var seasonEpisodes = _episodeService.GetEpisodesBySeason(series.Id, mappedSeasonNumber) ?? new List<Episode>();

                if (seasonEpisodes.Any() || mappedSeasonNumber <= 1)
                {
                    return new FranchiseResolution { Entry = series, Episodes = seasonEpisodes };
                }

                // "Title S02" while the entry has no season 2: the second main story entry
                return ResolveInFranchise(series, parsedEpisodeInfo, restrictToEntry, mode);
            }

            if (!parsedEpisodeInfo.IsAbsoluteNumbering)
            {
                if (parsedEpisodeInfo.IsPossibleSceneSeasonSpecial)
                {
                    var parsedSpecialEpisodeInfo = ParseSpecialEpisodeTitle(parsedEpisodeInfo, parsedEpisodeInfo.ReleaseTitle, series);

                    if (parsedSpecialEpisodeInfo != null)
                    {
                        return ResolveInFranchise(series, parsedSpecialEpisodeInfo, restrictToEntry, mode);
                    }
                }

                if (parsedEpisodeInfo.Special && mappedSeasonNumber != 0)
                {
                    return new FranchiseResolution { Entry = series };
                }

                // The episodes the search asked for need no lookup
                var requested = parsedEpisodeInfo.EpisodeNumbers?
                    .Select(n => searchCriteria?.Episodes.FirstOrDefault(e => e.SeasonNumber == mappedSeasonNumber && e.EpisodeNumber == n))
                    .ToList();

                if (requested is { Count: > 0 } && requested.All(e => e != null))
                {
                    return new FranchiseResolution { Entry = series, Episodes = requested };
                }
            }

            return ResolveInFranchise(series, parsedEpisodeInfo, restrictToEntry, mode);
        }

        // Explicit entry (disk scan, manual import, entry search): that entry's own numbers win.
        // From a grab (tracked/pending/completed download): resolved from the title like the grab did, so "Title - 13" is S2e1 every time.
        private FranchiseResolution ResolveInFranchise(Series series, ParsedEpisodeInfo info, bool restrictToEntry, GrabResolutionMode? mode)
        {
            // Manual (interactive override): the chosen entry's own numbers, the title is ignored
            var start = (mode == GrabResolutionMode.Manual ? null : FindTitleEntryInFranchise(series, info, mode == GrabResolutionMode.Title)) ?? series;
            var result = _franchiseEpisodeResolver.Resolve(start, info, restrictToEntry, series.Id);

            if (restrictToEntry)
            {
                result.Entry = series;
            }

            return result;
        }

        private Series FindTitleEntryInFranchise(Series series, ParsedEpisodeInfo info, bool fromGrab)
        {
            if (series.FranchiseId <= 0 || info.SeriesTitle.IsNullOrWhiteSpace())
            {
                return null;
            }

            var matches = FindByCleanTitle(info.SeriesTitle);

            if (matches.Count == 0)
            {
                matches = FindByFranchiseTitle(info.SeriesTitle);
            }

            if (!fromGrab && matches.Any(m => m.Id == series.Id))
            {
                return null;
            }

            matches = PreferRawTitleMatch(matches, info.SeriesTitle);

            var match = matches.Count == 1 ? matches[0] : SelectFranchiseEntry(matches);

            return match != null && match.FranchiseId == series.FranchiseId ? match : null;
        }
    }
}
