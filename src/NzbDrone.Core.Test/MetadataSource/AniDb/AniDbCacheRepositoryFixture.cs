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
            Subject.UpsertByAniDbId(AniDbCache.Create(7525, "<anime id=\"7525\">俺</anime>", DateTime.UtcNow.AddDays(-2)));
            Subject.UpsertByAniDbId(AniDbCache.Create(7525, "<anime id=\"7525\">updated</anime>", DateTime.UtcNow));

            AllStoredModels.Should().ContainSingle();
            Subject.FindByAniDbId(7525).GetXml().Should().Be("<anime id=\"7525\">updated</anime>");
            Subject.FindByAniDbId(1).Should().BeNull();
        }

        [Test]
        public void should_roundtrip_real_fixture_xml()
        {
            var xml = ReadAllText("Files/AniDb/7525.xml");

            Subject.UpsertByAniDbId(AniDbCache.Create(7525, xml, DateTime.UtcNow));

            Subject.FindByAniDbId(7525).GetXml().Should().Be(xml);
        }
    }
}
