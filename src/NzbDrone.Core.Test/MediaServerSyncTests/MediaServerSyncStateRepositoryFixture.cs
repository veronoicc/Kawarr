using System;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.MediaServerSync;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.MediaServerSyncTests
{
    [TestFixture]
    public class MediaServerSyncStateRepositoryFixture : DbTest<MediaServerSyncStateRepository, MediaServerSyncState>
    {
        [Test]
        public void should_round_trip_and_find_by_connection_and_franchise()
        {
            Subject.Insert(new MediaServerSyncState
            {
                NotificationId = 5,
                Kind = MediaServerSyncKind.Playlist,
                FranchiseId = 1,
                RemoteName = "Frieren",
                WatchOrderId = 7,
                RemoteId = "abc",
                ContentHash = "h",
                ItemIds = "a,b",
                LastSyncedAt = DateTime.UtcNow
            });

            var found = Subject.FindByFranchise(5, 1);

            found.Should().ContainSingle().Which.Kind.Should().Be(MediaServerSyncKind.Playlist);
            Subject.FindByFranchise(6, 1).Should().BeEmpty();
        }
    }
}
