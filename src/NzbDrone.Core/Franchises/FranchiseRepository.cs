using NzbDrone.Core.Datastore;
using NzbDrone.Core.Messaging.Events;

namespace NzbDrone.Core.Franchises
{
    public interface IFranchiseRepository : IBasicRepository<Franchise>
    {
    }

    public class FranchiseRepository : BasicRepository<Franchise>, IFranchiseRepository
    {
        public FranchiseRepository(IMainDatabase database, IEventAggregator eventAggregator)
            : base(database, eventAggregator)
        {
        }
    }
}
