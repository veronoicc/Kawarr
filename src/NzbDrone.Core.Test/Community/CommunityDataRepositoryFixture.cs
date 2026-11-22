using System;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Community;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.Community
{
    [TestFixture]
    public class CommunityDataRepositoryFixture : DbTest<CommunityDataRepository, CommunityDataEntry>
    {
        [Test]
        public void should_upsert_by_key()
        {
            Subject.UpsertByKey(new CommunityDataEntry { Key = "bad-releases", Json = "{\"a\":1}", FetchedAt = DateTime.UtcNow.AddDays(-2) });
            Subject.UpsertByKey(new CommunityDataEntry { Key = "bad-releases", Json = "{\"a\":2}", FetchedAt = DateTime.UtcNow });

            AllStoredModels.Should().ContainSingle();
            Subject.FindByKey("bad-releases").Json.Should().Be("{\"a\":2}");
            Subject.FindByKey("watch-orders").Should().BeNull();
        }
    }
}
