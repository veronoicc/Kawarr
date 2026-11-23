using NzbDrone.Common.Messaging;

namespace NzbDrone.Core.WatchOrders.Events
{
    // The orders of a franchise or its default order changed.
    public class WatchOrdersChangedEvent : IEvent
    {
        public int FranchiseId { get; private set; }

        public WatchOrdersChangedEvent(int franchiseId)
        {
            FranchiseId = franchiseId;
        }
    }
}
