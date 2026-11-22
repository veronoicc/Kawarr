using System.Collections.Generic;
using System.Linq;
using NzbDrone.Core.Datastore;
using NzbDrone.Core.Messaging.Events;

namespace NzbDrone.Core.Franchises
{
    public interface IAnimeRelationRepository : IBasicRepository<AnimeRelation>
    {
        List<AnimeRelation> FindByAniDbId(int aniDbId);
        List<AnimeRelation> FindByRelatedAniDbId(int relatedAniDbId);

        // Rows are stored exactly as AniDB returned them for this aid.
        void ReplaceFor(int aniDbId, List<AnimeRelation> relations);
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

        public void ReplaceFor(int aniDbId, List<AnimeRelation> relations)
        {
            DeleteMany(FindByAniDbId(aniDbId).Select(r => r.Id).ToList());
            InsertMany(relations);
        }
    }
}
