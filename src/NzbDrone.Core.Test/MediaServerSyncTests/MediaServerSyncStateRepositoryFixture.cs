using System;
using System.Linq;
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

        [Test]
        public void should_find_the_cursors_of_one_target_on_every_connection()
        {
            MediaServerSyncState Cursor(int connection, int target, MediaServerSyncKind kind = MediaServerSyncKind.PlayStateCursor) => new()
            {
                NotificationId = connection,
                Kind = kind,
                WatchOrderId = target,
                RemoteName = string.Empty,
                RemoteId = string.Empty,
                ContentHash = string.Empty,
                ItemIds = string.Empty,
                LastSyncedAt = DateTime.UtcNow
            };

            Subject.Insert(Cursor(5, 9));
            Subject.Insert(Cursor(6, 9));
            Subject.Insert(Cursor(5, 10));
            Subject.Insert(Cursor(5, 9, MediaServerSyncKind.Playlist));

            Subject.FindPlayStateCursorsOfTarget(9).Select(s => s.NotificationId).Should().BeEquivalentTo(new[] { 5, 6 });
        }
    }
}
