using System.Collections.Generic;
using NzbDrone.Core.Datastore;

namespace NzbDrone.Core.Franchises
{
    public class Franchise : ModelBase
    {
        public Franchise()
        {
            Tags = new HashSet<int>();
        }

        public string Title { get; set; }
        public int RootAniDbId { get; set; }
        public MonitorNewEntriesType MonitorNewEntries { get; set; }
        public int QualityProfileId { get; set; }
        public string RootFolderPath { get; set; }
        public HashSet<int> Tags { get; set; }
        public int? DefaultWatchOrderId { get; set; }
        public string Path { get; set; }
    }
}
