using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using NLog;
using NzbDrone.Common.Instrumentation;
using NzbDrone.Core.Datastore;

namespace NzbDrone.Core.Community
{
    // Last good copy of a community file; Key = full source URL, so data fetched from another URL is never served.
    public class CommunityDataEntry : ModelBase
    {
        public string Key { get; set; }
        public string Json { get; set; }
        public DateTime FetchedAt { get; set; }
    }

    public class BadReleaseList
    {
        private static readonly Logger Logger = NzbDroneLogger.GetLogger(typeof(BadReleaseList));

        private readonly object _lock = new();
        private IReadOnlyList<Regex> _patterns;

        [JsonRequired]
        public int Version { get; set; }

        [JsonRequired]
        public List<string> Groups { get; set; } = new();

        [JsonRequired]
        public List<string> TitlePatterns { get; set; } = new();

        [JsonRequired]
        public List<string> InfoHashes { get; set; } = new();

        // Compiled once per list; invalid patterns are logged and skipped, matching is time-boxed against catastrophic backtracking.
        [JsonIgnore]
        public IReadOnlyList<Regex> Patterns
        {
            get
            {
                lock (_lock)
                {
                    return _patterns ??= TitlePatterns.Select(Compile).Where(r => r != null).ToList();
                }
            }
        }

        // Called when a pattern times out: logged once, then never evaluated again.
        public void DropPattern(Regex pattern)
        {
            lock (_lock)
            {
                var current = Patterns;

                if (current.Contains(pattern))
                {
                    Logger.Warn("Community bad-release pattern {0} timed out, ignoring it", pattern);
                    _patterns = current.Where(r => r != pattern).ToList();
                }
            }
        }

        private static Regex Compile(string pattern)
        {
            try
            {
                return new Regex(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
            }
            catch (ArgumentException ex)
            {
                Logger.Warn("Ignoring invalid community bad-release pattern {0}: {1}", pattern, ex.Message);
                return null;
            }
        }
    }

    public class CommunityWatchOrderFile
    {
        [JsonRequired]
        public int Version { get; set; }

        [JsonRequired]
        public List<CommunityWatchOrder> Orders { get; set; } = new();
    }

    public class CommunityWatchOrder
    {
        [JsonRequired]
        public string Id { get; set; }

        [JsonRequired]
        public string Name { get; set; }

        public bool IsRoute { get; set; }
        public bool IsDefault { get; set; }

        [JsonRequired]
        public List<int> AniDbIds { get; set; } = new();

        [JsonRequired]
        public List<CommunityWatchOrderItem> Items { get; set; } = new();
    }

    public class CommunityWatchOrderItem
    {
        [JsonRequired]
        public int Aid { get; set; }

        [JsonRequired]
        public string Ep { get; set; }
    }
}
