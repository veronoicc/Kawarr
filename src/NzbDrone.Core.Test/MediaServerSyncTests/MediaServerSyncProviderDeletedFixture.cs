using System.Collections.Generic;
using Moq;
using NUnit.Framework;
using NzbDrone.Core.MediaServerSync;
using NzbDrone.Core.Notifications;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Core.ThingiProvider.Events;

namespace NzbDrone.Core.Test.MediaServerSyncTests
{
    [TestFixture]
    public class MediaServerSyncProviderDeletedFixture : CoreTest<MediaServerSyncService>
    {
        [Test]
        public void should_forget_the_state_of_a_deleted_connection_but_keep_remote_objects()
        {
            var rows = new List<MediaServerSyncState> { new() { Id = 1, NotificationId = 5 } };

            Mocker.GetMock<IMediaServerSyncStateRepository>().Setup(r => r.FindByNotification(5)).Returns(rows);

            Subject.Handle(new ProviderDeletedEvent<INotification>(5));

            Mocker.GetMock<IMediaServerSyncStateRepository>().Verify(r => r.DeleteMany(rows), Times.Once());
        }

        [Test]
        public void should_forget_the_cursors_a_deleted_progress_target_had_on_other_connections()
        {
            var cursors = new List<MediaServerSyncState> { new() { Id = 2, NotificationId = 5, Kind = MediaServerSyncKind.PlayStateCursor, WatchOrderId = 9 } };

            Mocker.GetMock<IMediaServerSyncStateRepository>().Setup(r => r.FindPlayStateCursorsOfTarget(9)).Returns(cursors);

            Subject.Handle(new ProviderDeletedEvent<INotification>(9));

            Mocker.GetMock<IMediaServerSyncStateRepository>().Verify(r => r.DeleteMany(cursors), Times.Once());
        }
    }
}
