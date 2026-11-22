using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Franchises;
using NzbDrone.Core.Franchises.Events;
using NzbDrone.Core.Messaging.Events;
using NzbDrone.Core.Tv;
using NzbDrone.Core.Tv.Events;

namespace NzbDrone.Core.Parser
{
    public record IndexedSeries(int SeriesId, int FranchiseId, string Title)
    {
        // Every raw title of the entry (display title, original, romaji/English/native, AniDB titles), punctuation kept.
        public IReadOnlyList<string> RawAliases { get; init; } = Array.Empty<string>();
    }

    // Text is the part of the searched text the alias matched, EndIndex the offset just behind it.
    public record TitleMatch(string Text, IReadOnlyList<IndexedSeries> Entries, int EndIndex);

    public interface IAnimeTitleIndex
    {
        // Longest library alias that starts the text on a word boundary (raw release text, the index normalizes it).
        TitleMatch FindLongestPrefix(string text);
        List<int> FindByTitle(string cleanTitle);
        List<int> FindByFranchiseTitle(string cleanTitle);

        // Cached read-only main story chain of a franchise (no AniDB fetch, no writes); null when unknown (a sequel/prequel without cached data).
        List<MainStoryEntry> GetMainStoryChain(int franchiseId);
        string GetSeriesTitle(int seriesId);
        void Invalidate();
    }

    // Every alias of every library entry plus the franchise titles, keyed by Parser.CleanSeriesTitle.
    // Lookups prefer an entry's own title over its synonyms over the franchise title, like the old lookup order did.
    public class AnimeTitleIndex : IAnimeTitleIndex,
                                   IHandle<SeriesAddedEvent>,
                                   IHandle<SeriesUpdatedEvent>,
                                   IHandle<SeriesEditedEvent>,
                                   IHandle<SeriesBulkEditedEvent>,
                                   IHandle<SeriesDeletedEvent>,
                                   IHandle<SeriesImportedEvent>,
                                   IHandle<FranchiseUpdatedEvent>
    {
        // ponytail: alias lookup tries at most the first 16 words of a title; a release title that names its series with more words
        // than that falls back to the regex parser, raise the cap if real titles start hitting it
        private const int MaxAliasWords = 16;

        private static readonly Regex WordRegex = new(@"[^\s._]+", RegexOptions.Compiled);

        private readonly ISeriesService _seriesService;
        private readonly IFranchiseRepository _franchiseRepository;
        private readonly IFranchiseService _franchiseService;
        private readonly object _lock = new();
        private readonly object _buildLock = new();

        private Snapshot _snapshot;
        private int _version;

        public AnimeTitleIndex(ISeriesService seriesService, IFranchiseRepository franchiseRepository, IFranchiseService franchiseService)
        {
            _seriesService = seriesService;
            _franchiseRepository = franchiseRepository;
            _franchiseService = franchiseService;
        }

        public TitleMatch FindLongestPrefix(string text)
        {
            if (text.IsNullOrWhiteSpace())
            {
                return null;
            }

            var snapshot = GetSnapshot();
            var words = WordRegex.Matches(text);
            var start = words.Count > 0 ? words[0].Index : 0;

            TitleMatch best = null;
            var bestLength = 0;

            for (var i = 0; i < Math.Min(words.Count, MaxAliasWords); i++)
            {
                var end = words[i].Index + words[i].Length;
                var alias = text.Substring(start, end - start);
                var key = alias.CleanSeriesTitle();

                // A word that cleans to nothing ("-", "|") only repeats the previous key; keep the shorter match
                if (key.IsNullOrWhiteSpace() || key.Length <= bestLength)
                {
                    continue;
                }

                var entries = snapshot.Find(key);

                if (entries.Count > 0)
                {
                    best = new TitleMatch(alias, entries, end);
                    bestLength = key.Length;
                }
            }

            return best == null ? null : PreferRawTitleMatch(best, text, start);
        }

        // Entries that differ only in punctuation share one cleaned alias ("…Nai" and "…Nai."): when the release spells one of an entry's
        // raw aliases exactly (the ones that produced the matched key, punctuation kept, case-insensitive, spaces/dots/underscores between
        // words alike), the longest such raw alias wins. Keyed on aliases, not the display title, so TitleLanguage does not matter.
        private static TitleMatch PreferRawTitleMatch(TitleMatch match, string text, int start)
        {
            if (match.Entries.Select(e => e.SeriesId).Distinct().Count() < 2)
            {
                return match;
            }

            var key = match.Text.CleanSeriesTitle();
            var rest = text.Substring(start);
            var raw = new List<(IndexedSeries Entry, int End)>();

            foreach (var entry in match.Entries)
            {
                var best = -1;

                foreach (var alias in entry.RawAliases.Where(a => a.CleanSeriesTitle() == key))
                {
                    var words = alias.Split((char[])null, StringSplitOptions.RemoveEmptyEntries).Select(Regex.Escape);
                    var found = Regex.Match(rest, "^" + string.Join(@"[\s._]+", words) + @"(?![\p{L}\p{N}])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

                    if (found.Success)
                    {
                        best = Math.Max(best, start + found.Length);
                    }
                }

                if (best >= 0)
                {
                    raw.Add((entry, best));
                }
            }

            if (raw.Count == 0)
            {
                return match;
            }

            var longest = raw.Max(r => r.End);
            var winners = raw.Where(r => r.End == longest).Select(r => r.Entry).ToList();

            if (winners.Count == match.Entries.Count)
            {
                return match;
            }

            return new TitleMatch(text.Substring(start, Math.Max(longest, match.EndIndex) - start), winners, Math.Max(longest, match.EndIndex));
        }

        public List<int> FindByTitle(string cleanTitle)
        {
            return GetSnapshot().FindTitle(cleanTitle).Select(e => e.SeriesId).ToList();
        }

        public List<int> FindByFranchiseTitle(string cleanTitle)
        {
            return GetSnapshot().FindFranchise(cleanTitle).Select(e => e.SeriesId).ToList();
        }

        public List<MainStoryEntry> GetMainStoryChain(int franchiseId)
        {
            return GetSnapshot().GetChain(franchiseId);
        }

        public string GetSeriesTitle(int seriesId)
        {
            return GetSnapshot().Titles.GetValueOrDefault(seriesId);
        }

        public void Invalidate()
        {
            lock (_lock)
            {
                _version++;
                _snapshot = null;
            }
        }

        public void Handle(SeriesAddedEvent message)
        {
            Invalidate();
        }

        public void Handle(SeriesUpdatedEvent message)
        {
            Invalidate();
        }

        public void Handle(SeriesEditedEvent message)
        {
            Invalidate();
        }

        public void Handle(SeriesBulkEditedEvent message)
        {
            Invalidate();
        }

        public void Handle(SeriesDeletedEvent message)
        {
            Invalidate();
        }

        public void Handle(SeriesImportedEvent message)
        {
            Invalidate();
        }

        public void Handle(FranchiseUpdatedEvent message)
        {
            Invalidate();
        }

        private Snapshot GetSnapshot()
        {
            lock (_lock)
            {
                if (_snapshot != null)
                {
                    return _snapshot;
                }
            }

            // Single-flight: concurrent cold callers queue here and the first one's build serves the rest.
            lock (_buildLock)
            {
                int version;

                lock (_lock)
                {
                    if (_snapshot != null)
                    {
                        return _snapshot;
                    }

                    version = _version;
                }

                // Built outside _lock so Invalidate never waits on a build; stored only if nothing invalidated the index
                // meanwhile, otherwise this caller still gets the data it asked for but the next one rebuilds.
                var built = Build();

                lock (_lock)
                {
                    if (_version == version)
                    {
                        _snapshot = built;
                    }
                }

                return built;
            }
        }

        private Snapshot Build()
        {
            var snapshot = new Snapshot(_franchiseService.GetCachedMainStoryChain);
            var series = _seriesService.GetAllSeries();
            var byAniDbId = new Dictionary<int, IndexedSeries>();

            foreach (var s in series)
            {
                var entry = new IndexedSeries(s.Id, s.FranchiseId, s.Title)
                {
                    RawAliases = new[] { s.Title, s.OriginalTitle, s.TitleRomaji, s.TitleEnglish, s.TitleNative }
                        .Concat(s.Titles?.Select(t => t.Title) ?? Enumerable.Empty<string>())
                        .Where(t => t.IsNotNullOrWhiteSpace())
                        .Distinct()
                        .ToList()
                };

                byAniDbId[s.AniDbId] = entry;
                snapshot.Titles[s.Id] = s.Title;

                snapshot.Own.Add(entry, new[] { s.Title, s.OriginalTitle });
                snapshot.Synonyms.Add(entry, new[] { s.TitleRomaji, s.TitleEnglish, s.TitleNative });

                if (s.Titles != null)
                {
                    snapshot.Synonyms.Add(entry, s.Titles.Select(t => t.Title));
                }
            }

            foreach (var franchise in _franchiseRepository.All())
            {
                if (byAniDbId.TryGetValue(franchise.RootAniDbId, out var root))
                {
                    snapshot.Franchises.Add(root, new[] { franchise.Title });
                }
            }

            return snapshot;
        }

        private class AliasMap
        {
            private readonly Dictionary<string, List<IndexedSeries>> _map = new();

            public void Add(IndexedSeries entry, IEnumerable<string> titles)
            {
                foreach (var title in titles.Where(t => t.IsNotNullOrWhiteSpace()))
                {
                    var key = title.CleanSeriesTitle();

                    if (key.IsNullOrWhiteSpace())
                    {
                        continue;
                    }

                    if (!_map.TryGetValue(key, out var list))
                    {
                        list = new List<IndexedSeries>();
                        _map[key] = list;
                    }

                    if (list.All(e => e.SeriesId != entry.SeriesId))
                    {
                        list.Add(entry);
                    }
                }
            }

            public IReadOnlyList<IndexedSeries> Get(string key)
            {
                return key.IsNotNullOrWhiteSpace() && _map.TryGetValue(key, out var list) ? list : Array.Empty<IndexedSeries>();
            }
        }

        private class Snapshot
        {
            private readonly ConcurrentDictionary<int, Lazy<List<MainStoryEntry>>> _chains = new();
            private readonly Func<int, List<MainStoryEntry>> _chainFactory;

            public Snapshot(Func<int, List<MainStoryEntry>> chainFactory)
            {
                _chainFactory = chainFactory;
            }

            public AliasMap Own { get; } = new();
            public AliasMap Synonyms { get; } = new();
            public AliasMap Franchises { get; } = new();
            public Dictionary<int, string> Titles { get; } = new();

            // Computed on first use per franchise and kept for the life of the snapshot (read-only, cached AniDB data).
            public List<MainStoryEntry> GetChain(int franchiseId)
            {
                return _chains.GetOrAdd(franchiseId, id => new Lazy<List<MainStoryEntry>>(() => _chainFactory(id), LazyThreadSafetyMode.PublicationOnly)).Value;
            }

            public IReadOnlyList<IndexedSeries> FindTitle(string key)
            {
                var own = Own.Get(key);

                return own.Count > 0 ? own : Synonyms.Get(key);
            }

            public IReadOnlyList<IndexedSeries> FindFranchise(string key)
            {
                return Franchises.Get(key);
            }

            public IReadOnlyList<IndexedSeries> Find(string key)
            {
                var title = FindTitle(key);

                return title.Count > 0 ? title : FindFranchise(key);
            }
        }
    }
}
