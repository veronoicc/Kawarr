using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Franchises;
using NzbDrone.Core.Messaging.Events;
using NzbDrone.Core.Tv;
using NzbDrone.Core.Tv.Events;

namespace NzbDrone.Core.Parser
{
    public record IndexedSeries(int SeriesId, int FranchiseId, string Title);

    // Text is the part of the searched text the alias matched, EndIndex the offset just behind it.
    public record TitleMatch(string Text, IReadOnlyList<IndexedSeries> Entries, int EndIndex);

    public interface IAnimeTitleIndex
    {
        // Longest library alias that starts the text on a word boundary (raw release text, the index normalizes it).
        TitleMatch FindLongestPrefix(string text);
        List<int> FindByTitle(string cleanTitle);
        List<int> FindByFranchiseTitle(string cleanTitle);
        void Invalidate();
    }

    // Every alias of every library entry plus the franchise titles, keyed by Parser.CleanSeriesTitle.
    // Lookups prefer an entry's own title over its synonyms over the franchise title, like the old lookup order did.
    public class AnimeTitleIndex : IAnimeTitleIndex,
                                   IHandle<SeriesAddedEvent>,
                                   IHandle<SeriesUpdatedEvent>,
                                   IHandle<SeriesDeletedEvent>,
                                   IHandle<SeriesImportedEvent>
    {
        private const int MaxAliasWords = 16;

        private static readonly Regex WordRegex = new(@"[^\s._]+", RegexOptions.Compiled);

        private readonly ISeriesService _seriesService;
        private readonly IFranchiseRepository _franchiseRepository;
        private readonly object _lock = new();

        private volatile Snapshot _snapshot;

        public AnimeTitleIndex(ISeriesService seriesService, IFranchiseRepository franchiseRepository)
        {
            _seriesService = seriesService;
            _franchiseRepository = franchiseRepository;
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

            return best;
        }

        public List<int> FindByTitle(string cleanTitle)
        {
            return GetSnapshot().FindTitle(cleanTitle).Select(e => e.SeriesId).ToList();
        }

        public List<int> FindByFranchiseTitle(string cleanTitle)
        {
            return GetSnapshot().FindFranchise(cleanTitle).Select(e => e.SeriesId).ToList();
        }

        public void Invalidate()
        {
            _snapshot = null;
        }

        public void Handle(SeriesAddedEvent message)
        {
            Invalidate();
        }

        public void Handle(SeriesUpdatedEvent message)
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

        private Snapshot GetSnapshot()
        {
            var snapshot = _snapshot;

            if (snapshot != null)
            {
                return snapshot;
            }

            lock (_lock)
            {
                _snapshot ??= Build();

                return _snapshot;
            }
        }

        private Snapshot Build()
        {
            var snapshot = new Snapshot();
            var series = _seriesService.GetAllSeries();
            var byAniDbId = new Dictionary<int, IndexedSeries>();

            foreach (var s in series)
            {
                var entry = new IndexedSeries(s.Id, s.FranchiseId, s.Title);

                byAniDbId[s.AniDbId] = entry;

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
            public AliasMap Own { get; } = new();
            public AliasMap Synonyms { get; } = new();
            public AliasMap Franchises { get; } = new();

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
