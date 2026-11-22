using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using NzbDrone.Core.Datastore;

namespace NzbDrone.Core.Community
{
    // Last good copy of a community file (Key = "bad-releases" | "watch-orders").
    public class CommunityDataEntry : ModelBase
    {
        public string Key { get; set; }
        public string Json { get; set; }
        public DateTime FetchedAt { get; set; }
    }

    public class BadReleaseList
    {
        private IReadOnlyList<Regex> _patterns;

        public int Version { get; set; }
        public List<string> Groups { get; set; } = new();
        public List<string> TitlePatterns { get; set; } = new();
        public List<string> InfoHashes { get; set; } = new();

        // Compiled once per list; invalid patterns are skipped, matching is time-boxed against catastrophic backtracking.
        [JsonIgnore]
        public IReadOnlyList<Regex> Patterns => _patterns ??= TitlePatterns.Select(Compile).Where(r => r != null).ToList();

        private static Regex Compile(string pattern)
        {
            try
            {
                return new Regex(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
            }
            catch (ArgumentException)
            {
                return null;
            }
        }
    }

    public class CommunityWatchOrderFile
    {
        public int Version { get; set; }
        public List<CommunityWatchOrder> Orders { get; set; } = new();
    }

    public class CommunityWatchOrder
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public bool IsRoute { get; set; }
        public bool IsDefault { get; set; }
        public List<int> AniDbIds { get; set; } = new();
        public List<CommunityWatchOrderItem> Items { get; set; } = new();
    }

    public class CommunityWatchOrderItem
    {
        public int Aid { get; set; }
        public string Ep { get; set; }
    }
}
