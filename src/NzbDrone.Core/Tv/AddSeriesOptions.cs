using NzbDrone.Core.Franchises;

namespace NzbDrone.Core.Tv
{
    public class AddSeriesOptions : MonitoringOptions
    {
        public bool SearchForMissingEpisodes { get; set; }
        public bool SearchForCutoffUnmetEpisodes { get; set; }

        // Also add every other entry of the franchise that is not in the library yet, monitored per Monitor.
        public bool AddFranchise { get; set; }

        // Policy for a franchise this add creates; ignored when the franchise already exists.
        public MonitorNewEntriesType? MonitorNewEntries { get; set; }

        // Regular episodes 1..N are watched on every list holding the entry.
        public int WatchedEpisodes { get; set; }
        public int EpisodesAhead { get; set; }
    }
}
