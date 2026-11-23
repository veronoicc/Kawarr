using System.Collections.Generic;
using NzbDrone.Core.Datastore;
using NzbDrone.Core.Messaging.Events;

namespace NzbDrone.Core.MediaServerSync
{
    public interface IMediaServerSyncStateRepository : IBasicRepository<MediaServerSyncState>
    {
        List<MediaServerSyncState> FindByFranchise(int notificationId, int franchiseId);
        List<MediaServerSyncState> FindByNotification(int notificationId);

        // Cursors kept for one progress target on every media server connection
        List<MediaServerSyncState> FindPlayStateCursorsOfTarget(int targetId);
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

        public List<MediaServerSyncState> FindByNotification(int notificationId)
        {
            return Query(x => x.NotificationId == notificationId);
        }

        public List<MediaServerSyncState> FindPlayStateCursorsOfTarget(int targetId)
        {
            return Query(x => x.Kind == MediaServerSyncKind.PlayStateCursor && x.WatchOrderId == targetId);
        }
    }
}
