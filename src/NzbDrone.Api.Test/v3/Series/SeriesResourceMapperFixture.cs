using System.Collections.Generic;
using System.Linq;
using FluentAssertions;
using Kawarr.Api.V3.Series;
using NUnit.Framework;
using NzbDrone.Core.Tv;

namespace NzbDrone.Api.Test.v3.Series
{
    [TestFixture]
    public class SeriesResourceMapperFixture
    {
        [Test]
        public void should_derive_legacy_fields()
        {
            var model = new NzbDrone.Core.Tv.Series
            {
                Id = 3,
                AniDbId = 9541,
                FranchiseId = 2,
                Format = AnimeFormat.TvSeries,
                Title = "Shingeki no Kyojin",
                Studios = new List<string> { "AIC Build", "Other" },
                BroadcastTimeJst = "00:00",
                Seasons = new List<Season>
                {
                    new Season { SeasonNumber = 0 },
                    new Season { SeasonNumber = 1 }
                }
            };

            var resource = model.ToResource();

            resource.SeriesType.Should().Be("anime");
            resource.Network.Should().Be("AIC Build");
            resource.AirTime.Should().Be("00:00");
            resource.Seasons.Select(s => s.SeasonNumber).Should().Equal(0, 1);
            resource.AniDbId.Should().Be(9541);
            resource.FranchiseId.Should().Be(2);
            resource.Format.Should().Be(AnimeFormat.TvSeries);
            resource.UseSceneNumbering.Should().BeFalse();
            resource.SeasonType.Should().Be("official");
            resource.TvRageId.Should().Be(0);
            resource.TvMazeId.Should().Be(0);
            resource.Certification.Should().BeNull();
        }

        [Test]
        public void should_round_trip_anidb_id_to_model()
        {
            var resource = new SeriesResource { AniDbId = 10944 };

            resource.ToModel().AniDbId.Should().Be(10944);
        }
    }
}
