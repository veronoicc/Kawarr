using System.Collections.Generic;
using FluentAssertions;
using Kawarr.Api.V3.Series;
using Kawarr.Http.REST;
using Moq;
using NUnit.Framework;
using NzbDrone.Core.MetadataSource.Mappings;
using NzbDrone.Test.Common;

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
            GivenMappings(Mapping(10944, "2"), Mapping(9541, "1"), Mapping(11803, "0"));

            Subject.ResolveAniDbId(133391).Should().Be(9541);
        }

        [Test]
        public void should_prefer_absolute_default_season_and_lowest_aid()
        {
            GivenMappings(Mapping(10944, "a"), Mapping(8000, "a"), Mapping(7000, "2"));

            Subject.ResolveAniDbId(133391).Should().Be(8000);
        }

        [Test]
        public void should_fall_back_to_lowest_aid_with_that_tvdb_id()
        {
            GivenMappings(Mapping(10944, "2"), Mapping(8000, "3"));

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

        [Test]
        public void should_resolve_anidb_id_from_tvdb_id_when_adding_without_anidb_id()
        {
            GivenMappings(Mapping(10944, "2"), Mapping(9541, "1"));

            var added = new NzbDrone.Core.Tv.Series { Id = 5, AniDbId = 9541, Images = new List<NzbDrone.Core.MediaCover.MediaCover>(), Seasons = new List<NzbDrone.Core.Tv.Season>() };

            NzbDrone.Core.Tv.Series passed = null;

            Mocker.GetMock<NzbDrone.Core.Tv.IAddSeriesService>()
                  .Setup(s => s.AddSeries(It.IsAny<NzbDrone.Core.Tv.Series>()))
                  .Callback<NzbDrone.Core.Tv.Series>(s => passed = s)
                  .Returns(added);

            Mocker.GetMock<NzbDrone.Core.Tv.ISeriesService>().Setup(s => s.GetSeries(5)).Returns(added);
            Mocker.GetMock<NzbDrone.Core.SeriesStats.ISeriesStatisticsService>()
                  .Setup(s => s.SeriesStatistics(It.IsAny<int>(), It.IsAny<int>()))
                  .Returns(new NzbDrone.Core.SeriesStats.SeriesStatistics());
            Mocker.GetMock<NzbDrone.Core.Tv.ISeriesTranslationService>()
                  .Setup(s => s.GetTranslations(It.IsAny<int>()))
                  .Returns(new List<NzbDrone.Core.Tv.SeriesTranslation>());

            Subject.AddSeries(new SeriesResource { TvdbId = 133391, AniDbId = 0 });

            passed.AniDbId.Should().Be(9541);
        }
    }
}
