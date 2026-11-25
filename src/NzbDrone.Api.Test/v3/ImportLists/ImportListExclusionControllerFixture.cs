using System.Collections.Generic;
using FluentAssertions;
using Kawarr.Api.V3.ImportLists;
using Kawarr.Http.REST;
using Moq;
using NUnit.Framework;
using NzbDrone.Core.ImportLists.Exclusions;
using NzbDrone.Core.MetadataSource.Mappings;
using NzbDrone.Test.Common;

namespace NzbDrone.Api.Test.v3.ImportLists
{
    [TestFixture]
    public class ImportListExclusionControllerFixture : TestBase<ImportListExclusionController>
    {
        [SetUp]
        public void Setup()
        {
            Mocker.GetMock<IImportListExclusionService>().Setup(s => s.All()).Returns(new List<ImportListExclusion>());
        }

        private void GivenMapping(int tvdbId, params int[] aniDbIds)
        {
            var mappings = new List<AnimeIdMapping>();

            foreach (var aid in aniDbIds)
            {
                mappings.Add(new AnimeIdMapping { AniDbId = aid, TvdbId = tvdbId, AnimeListsMapping = new AnimeListsEntry { DefaultTvdbSeason = "1" } });
            }

            Mocker.GetMock<IAnimeMappingService>().Setup(s => s.FindByTvdbId(tvdbId)).Returns(mappings);
        }

        [Test]
        public void should_resolve_anidb_id_from_tvdb_id_when_missing()
        {
            GivenMapping(133391, 10944, 9541);
            var resource = new ImportListExclusionResource { TvdbId = 133391, Title = "Shingeki no Kyojin" };

            Subject.ResolveAniDbId(resource);

            resource.AniDbId.Should().Be(9541);
        }

        [Test]
        public void should_keep_explicit_anidb_id()
        {
            var resource = new ImportListExclusionResource { AniDbId = 10944, TvdbId = 133391 };

            Subject.ResolveAniDbId(resource);

            resource.AniDbId.Should().Be(10944);
            Mocker.GetMock<IAnimeMappingService>().Verify(s => s.FindByTvdbId(It.IsAny<int>()), Times.Never());
        }

        [Test]
        public void should_return_400_when_no_entry_maps_to_tvdb_id()
        {
            GivenMapping(133391);

            var ex = Assert.Throws<BadRequestException>(() => Subject.ResolveAniDbId(new ImportListExclusionResource { TvdbId = 133391 }));

            ex.Content.Should().Be("No AniDB entry maps to TVDB id 133391");
        }

        [Test]
        public void should_reject_a_resolved_duplicate()
        {
            GivenMapping(133391, 9541);
            Mocker.GetMock<IImportListExclusionService>().Setup(s => s.All()).Returns(new List<ImportListExclusion> { new ImportListExclusion { Id = 1, AniDbId = 9541 } });

            Assert.Throws<BadRequestException>(() => Subject.ResolveAniDbId(new ImportListExclusionResource { TvdbId = 133391 }));
        }

        [Test]
        public void should_derive_tvdb_id_on_read_and_use_zero_when_unmapped()
        {
            Mocker.GetMock<IImportListExclusionService>().Setup(s => s.All()).Returns(new List<ImportListExclusion>
            {
                new ImportListExclusion { Id = 1, AniDbId = 9541, Title = "Shingeki no Kyojin" },
                new ImportListExclusion { Id = 2, AniDbId = 1, Title = "Unmapped" }
            });
            Mocker.GetMock<IAnimeMappingService>().Setup(s => s.FindByAniDbId(9541)).Returns(new AnimeIdMapping { AniDbId = 9541, TvdbId = 133391 });

#pragma warning disable CS0618
            var result = Subject.GetImportListExclusions();
#pragma warning restore CS0618

            result[0].AniDbId.Should().Be(9541);
            result[0].TvdbId.Should().Be(133391);
            result[1].TvdbId.Should().Be(0);
        }
    }
}
