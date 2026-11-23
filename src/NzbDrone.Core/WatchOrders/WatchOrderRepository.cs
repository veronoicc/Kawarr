using System.Collections.Generic;
using NzbDrone.Core.Datastore;
using NzbDrone.Core.Messaging.Events;

namespace NzbDrone.Core.WatchOrders
{
    public interface IWatchOrderRepository : IBasicRepository<WatchOrder>
    {
        List<WatchOrder> FindByFranchiseId(int franchiseId);
    }

    public class WatchOrderRepository : BasicRepository<WatchOrder>, IWatchOrderRepository
    {
        public WatchOrderRepository(IMainDatabase database, IEventAggregator eventAggregator)
            : base(database, eventAggregator)
        {
        }

        public List<WatchOrder> FindByFranchiseId(int franchiseId)
        {
            return Query(x => x.FranchiseId == franchiseId);
        }
    }
}
