using NzbDrone.Common.Messaging;

namespace NzbDrone.Core.Franchises.Events
{
    // Franchise membership, series assignment or title changed; caches derived from franchises must be rebuilt.
    public class FranchiseUpdatedEvent : IEvent
    {
    }
}
