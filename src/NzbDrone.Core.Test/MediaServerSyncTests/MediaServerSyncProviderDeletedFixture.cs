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
    }
}
