using System.Collections.Generic;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Http.HttpResults;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Serializer;
using NzbDrone.Core.MetadataSource.AniList;
using NzbDrone.Core.MetadataSource.Mappings;
using NzbDrone.Core.Tv;
using NzbDrone.Test.Common;
using Sonarr.Api.V5.Seasonal;

namespace NzbDrone.Api.Test.v5.Seasonal
{
    [TestFixture]
    public class SeasonalControllerFixture : TestBase<SeasonalController>
    {
        // Shape of AniList's Page.media for the seasonal query (SeasonFields in AniListClient).
        private const string AniListJson = @"[
          {""id"":21507,""idMal"":8769,""title"":{""romaji"":""Ore no Imouto ga Konna ni Kawaii Wake ga Nai"",""english"":""Oreimo"",""native"":""俺の妹がこんなに可愛いわけがない""},
           ""format"":""TV"",""episodes"":12,""studios"":{""nodes"":[{""name"":""AIC Build""}]},""startDate"":{""year"":2010,""month"":10,""day"":3},
           ""nextAiringEpisode"":null,""coverImage"":{""large"":""https://example.test/oreimo.jpg""},""genres"":[""Comedy""]},
          {""id"":999999,""idMal"":null,""title"":{""romaji"":""Unmapped Show"",""english"":null,""native"":null},
           ""format"":""ONA"",""episodes"":null,""studios"":{""nodes"":[]},""startDate"":{""year"":2010,""month"":null,""day"":null},
           ""nextAiringEpisode"":{""airingAt"":1285945200,""episode"":3},""coverImage"":{""large"":null},""genres"":[]}
        ]";

        [Test]
        public void should_join_anilist_with_mappings_and_library()
        {
            var media = JsonSerializer.Deserialize<List<AniListMedia>>(AniListJson, STJson.GetSerializerSettings());

            Mocker.GetMock<IAniListClient>().Setup(a => a.GetSeason("FALL", 2010)).Returns(media);
            Mocker.GetMock<IAnimeMappingService>().Setup(m => m.FindByAniListId(21507)).Returns(new AnimeIdMapping { AniDbId = 7525 });
            Mocker.GetMock<ISeriesService>().Setup(s => s.GetAllSeries()).Returns(new List<Series> { new Series { Id = 5, AniDbId = 7525, TitleSlug = "oreimo" } });

            var items = ((Ok<List<SeasonalResource>>)Subject.Get("fall", 2010).Result).Value;

            items.Should().HaveCount(2);
            items[0].AniDbId.Should().Be(7525);
            items[0].InLibrary.Should().BeTrue();
            items[0].SeriesId.Should().Be(5);
            items[0].TitleSlug.Should().Be("oreimo");
            items[0].Studio.Should().Be("AIC Build");
            items[0].StartDate.Should().Be(new System.DateTime(2010, 10, 3, 0, 0, 0, System.DateTimeKind.Utc));
            items[1].AniDbId.Should().BeNull();
            items[1].InLibrary.Should().BeFalse();
            items[1].NextAiringEpisode.Should().Be(3);
        }

        [Test]
        public void should_cache_anilist_season()
        {
            Mocker.GetMock<IAniListClient>().Setup(a => a.GetSeason("FALL", 2010)).Returns(new List<AniListMedia>());
            Mocker.GetMock<ISeriesService>().Setup(s => s.GetAllSeries()).Returns(new List<Series>());

            Subject.Get("FALL", 2010);
            Subject.Get("FALL", 2010);

            Mocker.GetMock<IAniListClient>().Verify(a => a.GetSeason("FALL", 2010), Times.Once());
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
