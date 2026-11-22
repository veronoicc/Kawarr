using System.Linq;
using NzbDrone.Core.Datastore;
using NzbDrone.Core.Messaging.Events;

namespace NzbDrone.Core.MetadataSource.AniDb
{
    public interface IAniDbCacheRepository : IBasicRepository<AniDbCache>
    {
        // BasicRepository.Find(int)/Upsert(model) address rows by primary key, so these address them by aid.
        AniDbCache FindByAniDbId(int aniDbId);
        void UpsertByAniDbId(AniDbCache cache);
    }

    public class AniDbCacheRepository : BasicRepository<AniDbCache>, IAniDbCacheRepository
    {
        public AniDbCacheRepository(IMainDatabase database, IEventAggregator eventAggregator)
            : base(database, eventAggregator)
        {
        }

        public AniDbCache FindByAniDbId(int aniDbId)
        {
            return Query(x => x.AniDbId == aniDbId).FirstOrDefault();
        }

        public void UpsertByAniDbId(AniDbCache cache)
        {
            var existing = FindByAniDbId(cache.AniDbId);

            if (existing == null)
            {
                Insert(cache);
                return;
            }

            cache.Id = existing.Id;
            Update(cache);
        }
    }
}
