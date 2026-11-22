namespace NzbDrone.Core.Tv
{
    public class AddSeriesOptions : MonitoringOptions
    {
        public bool SearchForMissingEpisodes { get; set; }
        public bool SearchForCutoffUnmetEpisodes { get; set; }

        // Also add every other entry of the franchise that is not in the library yet, monitored per Monitor.
        public bool AddFranchise { get; set; }
    }
}
