using System.Collections.Generic;
using NzbDrone.Core.Datastore;
using NzbDrone.Core.Messaging.Events;

namespace NzbDrone.Core.Franchises
{
    public interface IAnimeRelationRepository : IBasicRepository<AnimeRelation>
    {
        List<AnimeRelation> FindByAniDbId(int aniDbId);
        List<AnimeRelation> FindByRelatedAniDbId(int relatedAniDbId);
    }

    public class AnimeRelationRepository : BasicRepository<AnimeRelation>, IAnimeRelationRepository
    {
        public AnimeRelationRepository(IMainDatabase database, IEventAggregator eventAggregator)
            : base(database, eventAggregator)
        {
        }

        public List<AnimeRelation> FindByAniDbId(int aniDbId)
        {
            return Query(x => x.AniDbId == aniDbId);
        }

        public List<AnimeRelation> FindByRelatedAniDbId(int relatedAniDbId)
        {
            return Query(x => x.RelatedAniDbId == relatedAniDbId);
        }
    }
}
