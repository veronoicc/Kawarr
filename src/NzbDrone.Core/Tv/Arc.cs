using NzbDrone.Core.Datastore;

namespace NzbDrone.Core.Tv
{
    public class Arc : ModelBase
    {
        public int SeriesId { get; set; }
        public string Name { get; set; }
        public int Order { get; set; }
        public int StartEpisode { get; set; }
        public int EndEpisode { get; set; }
        public ArcSource Source { get; set; }
    }
}
