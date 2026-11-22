using NzbDrone.Core.Datastore;

namespace NzbDrone.Core.Franchises
{
    public class AnimeRelation : ModelBase
    {
        public int AniDbId { get; set; }
        public int RelatedAniDbId { get; set; }
        public AnimeRelationType RelationType { get; set; }
        public string RawType { get; set; }
    }
}
