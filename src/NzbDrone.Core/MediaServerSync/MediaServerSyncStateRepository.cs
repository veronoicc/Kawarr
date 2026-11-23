using System.Collections.Generic;
using NzbDrone.Core.Datastore;
using NzbDrone.Core.Messaging.Events;

namespace NzbDrone.Core.MediaServerSync
{
    public interface IMediaServerSyncStateRepository : IBasicRepository<MediaServerSyncState>
    {
        List<MediaServerSyncState> FindByFranchise(int notificationId, int franchiseId);
    }

    public class MediaServerSyncStateRepository : BasicRepository<MediaServerSyncState>, IMediaServerSyncStateRepository
    {
        public MediaServerSyncStateRepository(IMainDatabase database, IEventAggregator eventAggregator)
            : base(database, eventAggregator)
        {
        }

        public List<MediaServerSyncState> FindByFranchise(int notificationId, int franchiseId)
        {
            return Query(x => x.NotificationId == notificationId && x.FranchiseId == franchiseId);
        }
    }
}
