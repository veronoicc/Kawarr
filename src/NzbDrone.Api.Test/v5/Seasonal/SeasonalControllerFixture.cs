using System.Collections.Generic;
using System.Text.Json;
using FluentAssertions;
using Kawarr.Api.V5.Seasonal;
using Microsoft.AspNetCore.Http.HttpResults;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Serializer;
using NzbDrone.Core.MetadataSource.AniList;
using NzbDrone.Core.MetadataSource.Mappings;
using NzbDrone.Core.Tv;
using NzbDrone.Test.Common;

namespace NzbDrone.Api.Test.v5.Seasonal
{
    [TestFixture]
    public class SeasonalControllerFixture : TestBase<SeasonalController>
    {
        // Shape of AniList's Page.media for the seasonal query (SeasonFields in AniListClient).
        private const string AniListJson = @"[
          {""id"":16498,""idMal"":16498,""title"":{""romaji"":""Shingeki no Kyojin"",""english"":""Attack on Titan"",""native"":""進撃の巨人""},
           ""format"":""TV"",""episodes"":25,""studios"":{""nodes"":[{""name"":""Wit Studio""}]},""startDate"":{""year"":2013,""month"":4,""day"":7},
           ""nextAiringEpisode"":null,""coverImage"":{""large"":""https://example.test/shingeki-no-kyojin.jpg""},""genres"":[""Action""]},
          {""id"":999999,""idMal"":null,""title"":{""romaji"":""Unmapped Show"",""english"":null,""native"":null},
           ""format"":""ONA"",""episodes"":null,""studios"":{""nodes"":[]},""startDate"":{""year"":2013,""month"":null,""day"":null},
           ""nextAiringEpisode"":{""airingAt"":1365375600,""episode"":3},""coverImage"":{""large"":null},""genres"":[]}
        ]";

        [Test]
        public void should_join_anilist_with_mappings_and_library()
        {
            var media = JsonSerializer.Deserialize<List<AniListMedia>>(AniListJson, STJson.GetSerializerSettings());

            Mocker.GetMock<IAniListClient>().Setup(a => a.GetSeason("SPRING", 2013)).Returns(media);
            Mocker.GetMock<IAnimeMappingService>().Setup(m => m.FindByAniListId(16498)).Returns(new AnimeIdMapping { AniDbId = 9541 });
            Mocker.GetMock<ISeriesService>().Setup(s => s.GetAllSeries()).Returns(new List<Series> { new Series { Id = 5, AniDbId = 9541, TitleSlug = "shingeki-no-kyojin" } });

            var items = ((Ok<List<SeasonalResource>>)Subject.Get("spring", 2013).Result).Value;

            items.Should().HaveCount(2);
            items[0].AniDbId.Should().Be(9541);
            items[0].InLibrary.Should().BeTrue();
            items[0].SeriesId.Should().Be(5);
            items[0].TitleSlug.Should().Be("shingeki-no-kyojin");
            items[0].Studio.Should().Be("Wit Studio");
            items[0].StartDate.Should().Be(new System.DateTime(2013, 4, 7, 0, 0, 0, System.DateTimeKind.Utc));
            items[1].AniDbId.Should().BeNull();
            items[1].InLibrary.Should().BeFalse();
            items[1].NextAiringEpisode.Should().Be(3);
        }

        [Test]
        public void should_cache_anilist_season()
        {
            Mocker.GetMock<IAniListClient>().Setup(a => a.GetSeason("SPRING", 2013)).Returns(new List<AniListMedia>());
            Mocker.GetMock<ISeriesService>().Setup(s => s.GetAllSeries()).Returns(new List<Series>());

            Subject.Get("SPRING", 2013);
            Subject.Get("SPRING", 2013);

            Mocker.GetMock<IAniListClient>().Verify(a => a.GetSeason("SPRING", 2013), Times.Once());
        }

        [Test]
        public void should_reject_unknown_season()
        {
            Subject.Get("monsoon", 2010).Result.Should().BeOfType<BadRequest<string>>();
        }

        [TestCase(1939)]
        [TestCase(2100)]
        public void should_reject_out_of_range_year(int year)
        {
            Subject.Get("FALL", year).Result.Should().BeOfType<BadRequest<string>>();
            Mocker.GetMock<IAniListClient>().Verify(a => a.GetSeason(It.IsAny<string>(), It.IsAny<int>()), Times.Never());
        }
    }
}
