using System;
using System.Collections.Generic;
using System.Linq;
using NLog;
using NzbDrone.Core.Franchises;
using NzbDrone.Core.MetadataSource.AniDb;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.Parser
{
    public class FranchiseResolution
    {
        public Series Entry { get; set; }
        public List<Episode> Episodes { get; set; } = new();

        // Set only when no episode was found and the numbers belong to a main story entry that is not in the library.
        public int? MissingSiblingAniDbId { get; set; }
        public string MissingSiblingTitle { get; set; }

        public static string FormatMissingSibling(int? aniDbId, string title) => aniDbId == null ? null : $"Entry not in library: {title} (AniDB {aniDbId})";

        public string MissingSiblingMessage => FormatMissingSibling(MissingSiblingAniDbId, MissingSiblingTitle);
    }

    public interface IFranchiseEpisodeResolver
    {
        // restrictToEntry: only episodes of matchedEntry are returned (import of a file into a known entry), a missing sibling is still reported.
        FranchiseResolution Resolve(Series matchedEntry, ParsedEpisodeInfo info, bool restrictToEntry = false, int? restrictToSeriesId = null);
    }

    // §4.5: per-entry numbers, then absolute numbers over the main story chain, then TVDB / TMDB season-episode, then per-cour numbering, then fractional specials.
    // Every number is resolved on its own; the entry that holds most of the found episodes wins a cross-entry batch.
    public class FranchiseEpisodeResolver : IFranchiseEpisodeResolver
    {
        private readonly IEpisodeService _episodeService;
        private readonly ISeriesService _seriesService;
        private readonly IAnimeTitleIndex _titleIndex;
        private readonly IAniDbTitlesService _titlesService;
        private readonly Logger _logger;

        public FranchiseEpisodeResolver(IEpisodeService episodeService,
                                        ISeriesService seriesService,
                                        IAnimeTitleIndex titleIndex,
                                        IAniDbTitlesService titlesService,
                                        Logger logger)
        {
            _episodeService = episodeService;
            _seriesService = seriesService;
            _titleIndex = titleIndex;
            _titlesService = titlesService;
            _logger = logger;
        }

        public FranchiseResolution Resolve(Series matchedEntry, ParsedEpisodeInfo info, bool restrictToEntry = false, int? restrictToSeriesId = null)
        {
            var result = new FranchiseResolution { Entry = matchedEntry };

            if (info.IsSeasonExtra)
            {
                return result;
            }

            var scope = new Scope(this, matchedEntry);
            var found = new List<Episode>();
            int? missing = null;

            void Take(Episode episode, int? missingAniDbId)
            {
                if (episode != null && found.All(e => e.Id != episode.Id))
                {
                    found.Add(episode);
                }
                else if (episode == null && missingAniDbId != null)
                {
                    missing ??= missingAniDbId;
                }
            }

            foreach (var number in info.SpecialAbsoluteEpisodeNumbers ?? Array.Empty<decimal>())
            {
                Take(scope.FindFractional(number), null);
            }

            if (info.IsAbsoluteNumbering)
            {
                foreach (var number in info.AbsoluteEpisodeNumbers)
                {
                    var (episode, missingAniDbId) = ResolveAbsolute(scope, number, info.Special);

                    Take(episode, missingAniDbId);
                }
            }
            else if (info.FullSeason && !info.IsMultiSeason && info.SeasonNumbers.Any())
            {
                var (episodes, missingAniDbId) = ResolveFullSeason(scope, info.SeasonNumbers.First());

                foreach (var episode in episodes)
                {
                    Take(episode, null);
                }

                if (!episodes.Any())
                {
                    Take(null, missingAniDbId);
                }
            }
            else if (info.SeasonNumbers.Any())
            {
                foreach (var number in info.EpisodeNumbers ?? Array.Empty<int>())
                {
                    var (episode, missingAniDbId) = ResolveSeasonEpisode(scope, info.SeasonNumbers.First(), number);

                    Take(episode, missingAniDbId);
                }
            }

            if (restrictToEntry)
            {
                var onlyId = restrictToSeriesId ?? matchedEntry.Id;

                found = found.Where(e => e.SeriesId == onlyId).ToList();
            }

            if (found.Any())
            {
                var winner = found.GroupBy(e => e.SeriesId)
                                  .OrderByDescending(g => g.Count())
                                  .ThenByDescending(g => g.Key == matchedEntry.Id)
                                  .First();

                result.Entry = scope.Library.FirstOrDefault(s => s.Id == winner.Key) ?? matchedEntry;
                result.Episodes = winner.ToList();

                return result;
            }

            if (missing != null)
            {
                result.MissingSiblingAniDbId = missing;
                result.MissingSiblingTitle = GetTitle(missing.Value);
                _logger.Debug("{0} belongs to AniDB entry {1} which is not in the library", info.ReleaseTitle, missing);
            }

            return result;
        }

        private (Episode Episode, int? MissingAniDbId) ResolveAbsolute(Scope scope, int number, bool special)
        {
            if (special)
            {
                var special0 = _episodeService.FindEpisode(scope.Matched.Id, 0, number);

                if (special0 != null)
                {
                    return (special0, null);
                }
            }

            // Numbers inside the matched entry are its own: "Title 2nd Season - 05" is episode 5 of that entry
            var own = _episodeService.FindEpisode(scope.Matched.Id, 1, number);

            if (own != null)
            {
                return (own, null);
            }

            var (owner, offset) = scope.ChainEntryFor(number);

            if (owner == null)
            {
                return (null, null);
            }

            if (owner.SeriesId == null)
            {
                return (null, owner.AniDbId);
            }

            // The stored absolute numbers are a cache, the chain (or the user's offset override) is the truth
            var episode = scope.EpisodesOf(owner.SeriesId.Value).FirstOrDefault(e => e.SeasonNumber == 1 && e.EpisodeNumber == number - offset);

            return (episode, null);
        }

        private (List<Episode> Episodes, int? MissingAniDbId) ResolveFullSeason(Scope scope, int season)
        {
            // Entries carry only season 0 and 1; "Title S02" names the second main story entry
            var owner = season > 1 ? scope.ChainEntryAt(season - 1) : null;

            if (owner == null)
            {
                return (new List<Episode>(), null);
            }

            if (owner.SeriesId == null)
            {
                return (new List<Episode>(), owner.AniDbId);
            }

            return (scope.EpisodesOf(owner.SeriesId.Value).Where(e => e.SeasonNumber == 1).ToList(), null);
        }

        private (Episode Episode, int? MissingAniDbId) ResolveSeasonEpisode(Scope scope, int season, int number)
        {
            // The matched entry's own AniDB address (season 1 regular, season 0 specials; entries carry no other seasons)
            var own = _episodeService.FindEpisode(scope.Matched.Id, season, number);

            if (own != null)
            {
                return (own, null);
            }

            var mapped = scope.FindMapped(season, number);

            if (mapped != null)
            {
                return (mapped, null);
            }

            // Per-cour numbering: S02E05 is episode 5 of the second main story entry
            var owner = season >= 1 ? scope.ChainEntryAt(season - 1) : null;

            if (owner == null)
            {
                return (null, null);
            }

            if (owner.SeriesId == null)
            {
                return (null, owner.AniDbId);
            }

            return (_episodeService.FindEpisode(owner.SeriesId.Value, 1, number), null);
        }

        private string GetTitle(int aniDbId)
        {
            var titles = _titlesService.GetTitles(aniDbId);
            var title = titles?.FirstOrDefault(t => string.Equals(t.Type, "main", StringComparison.OrdinalIgnoreCase)) ?? titles?.FirstOrDefault();

            return title?.Title ?? "Unknown entry";
        }

        // Lazy per-call view of the franchise: library entries, their episodes and the main story chain are only loaded when a number leaves the matched entry.
        private class Scope
        {
            private readonly FranchiseEpisodeResolver _resolver;
            private readonly Dictionary<int, List<Episode>> _episodes = new();
            private List<Series> _library;
            private List<MainStoryEntry> _chain;
            private bool _chainLoaded;

            public Scope(FranchiseEpisodeResolver resolver, Series matched)
            {
                _resolver = resolver;
                Matched = matched;
            }

            public Series Matched { get; }

            public List<Series> Library
            {
                get
                {
                    if (_library == null)
                    {
                        var siblings = Matched.FranchiseId > 0 ? _resolver._seriesService.FindByFranchiseId(Matched.FranchiseId) : null;

                        _library = new List<Series> { Matched };
                        _library.AddRange((siblings ?? new List<Series>()).Where(s => s.Id != Matched.Id));
                    }

                    return _library;
                }
            }

            // Null when the matched entry is not part of its franchise's main story (side stories count nothing but their own numbers).
            private List<MainStoryEntry> Chain
            {
                get
                {
                    if (!_chainLoaded)
                    {
                        _chainLoaded = true;

                        var chain = Matched.FranchiseId > 0 ? _resolver._titleIndex.GetMainStoryChain(Matched.FranchiseId) : null;

                        _chain = chain != null && chain.Any(c => c.AniDbId == Matched.AniDbId) ? chain : null;
                    }

                    return _chain;
                }
            }

            // The owning chain entry with its effective offset: a library entry's AbsoluteOffsetOverride wins over the chain's.
            public (MainStoryEntry Entry, int Offset) ChainEntryFor(int absoluteNumber)
            {
                if (Chain == null)
                {
                    return (null, 0);
                }

                foreach (var c in Chain)
                {
                    var library = c.SeriesId == null ? null : Library.FirstOrDefault(s => s.Id == c.SeriesId);
                    var offset = library?.AbsoluteOffsetOverride ?? c.AbsoluteOffset;

                    if (absoluteNumber > offset && absoluteNumber <= offset + c.EpisodeCount)
                    {
                        return (c, offset);
                    }
                }

                return (null, 0);
            }

            public MainStoryEntry ChainEntryAt(int index)
            {
                return Chain?.ElementAtOrDefault(index);
            }

            public List<Episode> EpisodesOf(int seriesId)
            {
                if (!_episodes.TryGetValue(seriesId, out var episodes))
                {
                    episodes = _resolver._episodeService.GetEpisodeBySeries(seriesId) ?? new List<Episode>();
                    _episodes[seriesId] = episodes;
                }

                return episodes;
            }

            public Episode FindFractional(decimal number)
            {
                foreach (var entry in Library)
                {
                    var episode = EpisodesOf(entry.Id).FirstOrDefault(e => e.FractionalNumber == number);

                    if (episode != null)
                    {
                        return episode;
                    }
                }

                return null;
            }

            // Parsed season/episode taken as TVDB numbering, then as TMDB numbering, across the library entries of the franchise.
            public Episode FindMapped(int season, int number)
            {
                foreach (var entry in Library)
                {
                    var episode = EpisodesOf(entry.Id).FirstOrDefault(e => e.TvdbSeasonNumber == season && e.TvdbEpisodeNumber == number);

                    if (episode != null)
                    {
                        return episode;
                    }
                }

                foreach (var entry in Library)
                {
                    var episode = EpisodesOf(entry.Id).FirstOrDefault(e => e.TmdbSeasonNumber == season && e.TmdbEpisodeNumber == number);

                    if (episode != null)
                    {
                        return episode;
                    }
                }

                return null;
            }
        }
    }
}
