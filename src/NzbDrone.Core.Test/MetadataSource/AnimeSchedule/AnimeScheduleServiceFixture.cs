using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Serializer;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.MetadataSource.AnimeSchedule;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Core.Tv;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.MetadataSource.AnimeSchedule
{
    [TestFixture]
    public class AnimeScheduleServiceFixture : CoreTest<AnimeScheduleService>
    {
        private Series _series;
        private Episode _episode1;
        private Episode _episode2;
        private Episode _special;

        private static List<AnimeScheduleTimetableEntry> Timetable(string name)
        {
            var json = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Files", "AnimeSchedule", name));

            return JsonSerializer.Deserialize<List<AnimeScheduleTimetableEntry>>(json, STJson.GetSerializerSettings());
        }

        [SetUp]
        public void Setup()
        {
            _series = new Series { Id = 1, AniDbId = 9541, Status = SeriesStatusType.Continuing };
            _episode1 = new Episode { Id = 1, SeriesId = 1, EpisodeType = AniDbEpisodeType.Regular, EpisodeNumber = 1 };
            _episode2 = new Episode { Id = 2, SeriesId = 1, EpisodeType = AniDbEpisodeType.Regular, EpisodeNumber = 2 };
            _special = new Episode { Id = 3, SeriesId = 1, EpisodeType = AniDbEpisodeType.Special, EpisodeNumber = 1 };

            Mocker.GetMock<IConfigService>().SetupGet(c => c.AnimeScheduleToken).Returns("token");
            Mocker.GetMock<ISeriesService>().Setup(s => s.GetSeriesByStatus(SeriesStatusType.Continuing)).Returns(new List<Series> { _series });
            Mocker.GetMock<ISeriesService>().Setup(s => s.GetSeriesByStatus(SeriesStatusType.Upcoming)).Returns(new List<Series>());
            Mocker.GetMock<IEpisodeService>().Setup(s => s.GetEpisodeBySeries(1)).Returns(new List<Episode> { _episode1, _episode2, _special });

            Mocker.GetMock<IAnimeScheduleClient>().Setup(c => c.FindRoute(9541)).Returns("test-anime");
            Mocker.GetMock<IAnimeScheduleClient>().Setup(c => c.GetTimetable("sub", It.IsAny<int>(), It.IsAny<int>())).Returns(() => Timetable("timetable-sub.json"));
            Mocker.GetMock<IAnimeScheduleClient>().Setup(c => c.GetTimetable("dub", It.IsAny<int>(), It.IsAny<int>())).Returns(() => Timetable("timetable-dub.json"));
        }

        [Test]
        public void should_set_stream_and_dub_times_by_route()
        {
            Subject.Refresh();

            _series.AnimeScheduleRoute.Should().Be("test-anime");
            Mocker.GetMock<ISeriesRepository>().Verify(r => r.SetFields(_series, It.IsAny<System.Linq.Expressions.Expression<Func<Series, object>>[]>()), Times.Once());

            _episode1.StreamAirDateUtc.Should().Be(new DateTime(2025, 1, 5, 15, 30, 0, DateTimeKind.Utc));
            _episode1.DubAirDateUtc.Should().Be(new DateTime(2025, 1, 12, 17, 0, 0, DateTimeKind.Utc));
            _episode1.DelayedUntilUtc.Should().BeNull();

            // delayed-air carries delayedUntil; the other route's entry must not leak in
            _episode2.StreamAirDateUtc.Should().Be(new DateTime(2025, 1, 12, 15, 30, 0, DateTimeKind.Utc));
            _episode2.DelayedUntilUtc.Should().Be(new DateTime(2025, 1, 19, 15, 30, 0, DateTimeKind.Utc));
            _episode2.DubAirDateUtc.Should().BeNull();

            // specials are not addressed by AnimeSchedule episode numbers
            _special.StreamAirDateUtc.Should().BeNull();

            Mocker.GetMock<IEpisodeService>()
                  .Verify(s => s.UpdateMany(It.Is<List<Episode>>(l => l.Count == 2)), Times.Once());
            Mocker.GetMock<IEpisodeAvailabilityService>()
                  .Verify(s => s.Stamp(_series, It.IsAny<IEnumerable<Episode>>()), Times.Once());
        }

        [Test]
        public void should_reuse_stored_route_without_lookup()
        {
            _series.AnimeScheduleRoute = "test-anime";

            Subject.Refresh();

            Mocker.GetMock<IAnimeScheduleClient>().Verify(c => c.FindRoute(It.IsAny<int>()), Times.Never());
            _episode1.StreamAirDateUtc.Should().NotBeNull();
        }

        [Test]
        public void should_skip_without_token()
        {
            Mocker.GetMock<IConfigService>().SetupGet(c => c.AnimeScheduleToken).Returns(string.Empty);

            Subject.Refresh();

            Mocker.GetMock<IAnimeScheduleClient>().VerifyNoOtherCalls();
            Mocker.GetMock<IEpisodeService>().Verify(s => s.UpdateMany(It.IsAny<List<Episode>>()), Times.Never());
        }

        [Test]
        public void should_not_fetch_timetables_when_no_entry_has_a_route()
        {
            Mocker.GetMock<IAnimeScheduleClient>().Setup(c => c.FindRoute(9541)).Returns((string)null);

            Subject.Refresh();

            Mocker.GetMock<IAnimeScheduleClient>().Verify(c => c.GetTimetable(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<int>()), Times.Never());
        }

        [Test]
        public void should_keep_going_when_animeschedule_fails()
        {
            Mocker.GetMock<IAnimeScheduleClient>().Setup(c => c.GetTimetable(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<int>())).Throws(new AnimeScheduleException("HTTP 401"));

            Subject.Invoking(s => s.Refresh()).Should().NotThrow();

            ExceptionVerification.ExpectedWarns(1);
            Mocker.GetMock<IEpisodeService>().Verify(s => s.UpdateMany(It.IsAny<List<Episode>>()), Times.Never());
        }
    }
}
