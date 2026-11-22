using System.Linq;
using NzbDrone.Core.Datastore;
using NzbDrone.Core.Messaging.Events;

namespace NzbDrone.Core.Community
{
    public interface ICommunityDataRepository : IBasicRepository<CommunityDataEntry>
    {
        CommunityDataEntry FindByKey(string key);
        void UpsertByKey(CommunityDataEntry entry);
    }

    public class CommunityDataRepository : BasicRepository<CommunityDataEntry>, ICommunityDataRepository
    {
        public CommunityDataRepository(IMainDatabase database, IEventAggregator eventAggregator)
            : base(database, eventAggregator)
        {
        }

        public CommunityDataEntry FindByKey(string key)
        {
            return Query(x => x.Key == key).FirstOrDefault();
        }

        public void UpsertByKey(CommunityDataEntry entry)
        {
            var existing = FindByKey(entry.Key);

            if (existing == null)
            {
                Insert(entry);
                return;
            }

            entry.Id = existing.Id;
            Update(entry);
        }
    }
}
