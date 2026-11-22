using NzbDrone.Core.Datastore;

namespace NzbDrone.Core.MetadataSource.AniDb
{
    public class AniDbTitle : ModelBase
    {
        public int AniDbId { get; set; }
        public string Title { get; set; }

        // xml:lang as used by AniDB (x-jat, en, ja, ...)
        public string Language { get; set; }

        // main, official, syn, short (raw titles-dump value)
        public string Type { get; set; }

        // Parser.CleanSeriesTitle(Title), indexed for lookups
        public string CleanTitle { get; set; }
    }
}
