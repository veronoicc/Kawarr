using System.Collections.Generic;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.MetadataSource.Mappings;
using NzbDrone.Test.Common;
using Sonarr.Api.V3.Series;
using Sonarr.Http.REST;

namespace NzbDrone.Api.Test.v3.Series
{
    [TestFixture]
    public class SeriesControllerFixture : TestBase<SeriesController>
    {
        private static AnimeIdMapping Mapping(int aniDbId, string defaultSeason)
        {
            return new AnimeIdMapping
            {
                AniDbId = aniDbId,
                TvdbId = 133391,
                AnimeListsMapping = new AnimeListsEntry { DefaultTvdbSeason = defaultSeason }
            };
        }

        private void GivenMappings(params AnimeIdMapping[] mappings)
        {
            Mocker.GetMock<IAnimeMappingService>()
                  .Setup(s => s.FindByTvdbId(133391))
                  .Returns(new List<AnimeIdMapping>(mappings));
        }

        [Test]
        public void should_resolve_tvdb_id_to_main_entry()
        {
            GivenMappings(Mapping(9134, "2"), Mapping(7525, "1"), Mapping(11981, "0"));

            Subject.ResolveAniDbId(133391).Should().Be(7525);
        }

        [Test]
        public void should_prefer_absolute_default_season_and_lowest_aid()
        {
            GivenMappings(Mapping(9134, "a"), Mapping(8000, "a"), Mapping(7000, "2"));

            Subject.ResolveAniDbId(133391).Should().Be(8000);
        }

        [Test]
        public void should_fall_back_to_lowest_aid_with_that_tvdb_id()
        {
            GivenMappings(Mapping(9134, "2"), Mapping(8000, "3"));

            Subject.ResolveAniDbId(133391).Should().Be(8000);
        }

        [Test]
        public void should_return_400_when_no_entry_maps()
        {
            GivenMappings();

            var ex = Assert.Throws<BadRequestException>(() => Subject.ResolveAniDbId(133391));

            ex.StatusCode.Should().Be(System.Net.HttpStatusCode.BadRequest);
            ex.Content.Should().Be("No AniDB entry maps to TVDB id 133391");
        }
    }
}
