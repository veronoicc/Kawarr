using System;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.MetadataSource.AniDb;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.MetadataSource.AniDb
{
    [TestFixture]
    public class AniDbCacheRepositoryFixture : DbTest<AniDbCacheRepository, AniDbCache>
    {
        [Test]
        public void should_upsert_by_aid_and_roundtrip_xml()
        {
            Subject.UpsertByAniDbId(AniDbCache.Create(9541, "<anime id=\"9541\">進</anime>", DateTime.UtcNow.AddDays(-2)));
            Subject.UpsertByAniDbId(AniDbCache.Create(9541, "<anime id=\"9541\">updated</anime>", DateTime.UtcNow));

            AllStoredModels.Should().ContainSingle();
            Subject.FindByAniDbId(9541).GetXml().Should().Be("<anime id=\"9541\">updated</anime>");
            Subject.FindByAniDbId(1).Should().BeNull();
        }

        [Test]
        public void should_roundtrip_real_fixture_xml()
        {
            var xml = ReadAllText("Files/AniDb/9541.xml");

            Subject.UpsertByAniDbId(AniDbCache.Create(9541, xml, DateTime.UtcNow));

            Subject.FindByAniDbId(9541).GetXml().Should().Be(xml);
        }
    }
}
