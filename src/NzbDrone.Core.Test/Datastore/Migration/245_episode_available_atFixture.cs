using System;
using System.Linq;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Datastore.Migration;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.Datastore.Migration
{
    [TestFixture]
    public class episode_available_atFixture : MigrationTest<episode_available_at>
    {
        [Test]
        public void should_backfill_available_at_from_stream_time_else_air_time_plus_default_delay_and_leave_unknown_null()
        {
            var air = new DateTime(2025, 1, 5, 15, 0, 0, DateTimeKind.Utc);
            var stream = air.AddMinutes(90);

            var db = WithMigrationTestDb(c => InsertEpisodes(c, air, stream));

            var rows = db.Query<Episode245>("SELECT \"EpisodeNumber\", \"AvailableAtUtc\" FROM \"Episodes\" ORDER BY \"EpisodeNumber\"").ToList();

            rows.Should().HaveCount(3);
            rows[0].AvailableAtUtc.Should().Be(stream);
            rows[1].AvailableAtUtc.Should().Be(air.AddMinutes(60));
            rows[2].AvailableAtUtc.Should().BeNull();
        }

        [Test]
        public void should_add_the_configured_streaming_delay_when_backfilling()
        {
            var air = new DateTime(2025, 1, 5, 15, 0, 0, DateTimeKind.Utc);

            var db = WithMigrationTestDb(c =>
            {
                c.Insert.IntoTable("Config").Row(new { Key = "streamingdelayminutes", Value = "120" });
                InsertEpisodes(c, air, air.AddMinutes(90));
            });

            var rows = db.Query<Episode245>("SELECT \"EpisodeNumber\", \"AvailableAtUtc\" FROM \"Episodes\" ORDER BY \"EpisodeNumber\"").ToList();

            rows[1].AvailableAtUtc.Should().Be(air.AddMinutes(120));
        }

        private static void InsertEpisodes(episode_available_at c, DateTime air, DateTime stream)
        {
            c.Insert.IntoTable("Episodes").Row(new { AniDbEpisodeId = 1, SeriesId = 1, SeasonNumber = 1, EpisodeNumber = 1, Monitored = true, EpisodeFileId = 0, Runtime = 0, AirDateUtc = air, StreamAirDateUtc = stream });
            c.Insert.IntoTable("Episodes").Row(new { AniDbEpisodeId = 2, SeriesId = 1, SeasonNumber = 1, EpisodeNumber = 2, Monitored = true, EpisodeFileId = 0, Runtime = 0, AirDateUtc = air });
            c.Insert.IntoTable("Episodes").Row(new { AniDbEpisodeId = 3, SeriesId = 1, SeasonNumber = 1, EpisodeNumber = 3, Monitored = true, EpisodeFileId = 0, Runtime = 0 });
        }

        public class Episode245
        {
            public int EpisodeNumber { get; set; }
            public DateTime? AvailableAtUtc { get; set; }
        }
    }
}
