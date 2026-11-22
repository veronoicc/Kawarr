using System;
using System.Collections.Generic;
using System.Linq;
using NzbDrone.Core.CustomFormats;
using NzbDrone.Core.Download.Clients;
using NzbDrone.Core.Languages;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.Parser.Model
{
    public class RemoteEpisode
    {
        public ReleaseInfo Release { get; set; }
        public ParsedEpisodeInfo ParsedEpisodeInfo { get; set; }
        public int? MappedSeasonNumber { get; set; }
        public Series Series { get; set; }
        public List<Series> AmbiguousSeries { get; set; } = new List<Series>();
        public List<Episode> Episodes { get; set; }

        // Set when the release's numbers belong to a main story entry that is not in the library (no episodes are mapped then)
        public int? MissingSiblingAniDbId { get; set; }
        public string MissingSiblingTitle { get; set; }

        // How the episodes were resolved at grab time; every later flow (tracked, pending, import) must resolve the same way
        public GrabResolutionMode ResolutionMode { get; set; }
        public bool EpisodeRequested { get; set; }
        public bool DownloadAllowed { get; set; }
        public TorrentSeedConfiguration SeedConfiguration { get; set; }
        public List<CustomFormat> CustomFormats { get; set; }
        public int CustomFormatScore { get; set; }
        public SeriesMatchType SeriesMatchType { get; set; }
        public List<Language> Languages { get; set; }
        public ReleaseSourceType ReleaseSource { get; set; }

        public RemoteEpisode()
        {
            Episodes = new List<Episode>();
            CustomFormats = new List<CustomFormat>();
            Languages = new List<Language>();
        }

        public bool IsRecentEpisode()
        {
            return Episodes.Any(e => e.AirDateUtc >= DateTime.UtcNow.Date.AddDays(-14));
        }

        public override string ToString()
        {
            return Release.Title;
        }
    }

    public enum GrabResolutionMode
    {
        // From the release title (RSS grab, or a search grab that landed in another entry)
        Title = 0,

        // Against the searched entry's own numbers
        Explicit = 1,

        // Chosen by the user in an interactive search override: the chosen entry's own numbers, the title is ignored
        Manual = 2
    }

    public enum ReleaseSourceType
    {
        Unknown = 0,
        Rss = 1,
        Search = 2,
        UserInvokedSearch = 3,
        InteractiveSearch = 4,
        ReleasePush = 5
    }
}
