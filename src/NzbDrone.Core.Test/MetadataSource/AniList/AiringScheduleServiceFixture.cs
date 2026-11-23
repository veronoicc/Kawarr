using System;
using System.Collections.Generic;
using System.Linq;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Core.MetadataSource.AniList;
using NzbDrone.Core.MetadataSource.AnimeSchedule;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Core.Tv;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.MetadataSource.AniList
{
    [TestFixture]
    public class AiringScheduleServiceFixture : CoreTest<AiringScheduleService>
    {
        private static readonly DateTime Ep1 = new DateTime(2025, 1, 5, 15, 30, 0, DateTimeKind.Utc);
        private static readonly DateTime Ep2 = Ep1.AddDays(7);

        private Series _series;
        private Episode _episode1;
        private Episode _episode2;
        private Episode _special;
        private AniListMedia _media;

        [SetUp]
        public void Setup()
        {
            _series = new Series { Id = 1, Status = SeriesStatusType.Continuing, AniListIds = new HashSet<int> { 100 } };
            _episode1 = new Episode { Id = 1, SeriesId = 1, EpisodeType = AniDbEpisodeType.Regular, EpisodeNumber = 1, AirDateUtc = Ep1 };
            _episode2 = new Episode { Id = 2, SeriesId = 1, EpisodeType = AniDbEpisodeType.Regular, EpisodeNumber = 2, AirDateUtc = Ep2 };
            _special = new Episode { Id = 3, SeriesId = 1, EpisodeType = AniDbEpisodeType.Special, EpisodeNumber = 2, AirDateUtc = Ep2 };

            _media = new AniListMedia
            {
                Id = 100,
                AiringSchedule = new AniListAiringSchedule
                {
                    Nodes = new List<AniListNextAiring>
                    {
                        new AniListNextAiring { Episode = 1, AiringAt = new DateTimeOffset(Ep1).ToUnixTimeSeconds() },
                        new AniListNextAiring { Episode = 2, AiringAt = new DateTimeOffset(Ep2).ToUnixTimeSeconds() }
                    }
                }
            };

            Mocker.GetMock<ISeriesService>().Setup(s => s.GetSeriesByStatus(SeriesStatusType.Continuing)).Returns(new List<Series> { _series });
            Mocker.GetMock<ISeriesService>().Setup(s => s.GetSeriesByStatus(SeriesStatusType.Upcoming)).Returns(new List<Series>());
            Mocker.GetMock<IEpisodeService>().Setup(s => s.GetEpisodeBySeries(1)).Returns(new List<Episode> { _episode1, _episode2, _special });
            Mocker.GetMock<IAniListClient>().Setup(c => c.GetMediaBatch(It.IsAny<IEnumerable<int>>())).Returns(() => new List<AniListMedia> { _media });
        }

        private void VerifyUpdated(params Episode[] episodes)
        {
            Mocker.GetMock<IEpisodeService>()
                  .Verify(s => s.UpdateMany(It.Is<List<Episode>>(l => l.SequenceEqual(episodes))), Times.Once());
        }

        [Test]
        public void should_update_air_dates_from_anilist()
        {
            _media.AiringSchedule.Nodes[0].AiringAt = new DateTimeOffset(Ep1.AddHours(2)).ToUnixTimeSeconds();

            Subject.Execute(new RefreshAiringScheduleCommand());

            _episode1.AirDateUtc.Should().Be(Ep1.AddHours(2));
            _episode1.AirDate.Should().Be("2025-01-06");
            _episode1.DelayedUntilUtc.Should().BeNull();
            _episode2.AirDateUtc.Should().Be(Ep2);
            VerifyUpdated(_episode1);
            Mocker.GetMock<IEpisodeAvailabilityService>().Verify(s => s.Stamp(_series, It.Is<IEnumerable<Episode>>(e => e.Single() == _episode1)), Times.Once());
        }

        [Test]
        public void should_flag_delay_when_pushed_back()
        {
            var newDate = Ep2.AddDays(7);
            _media.AiringSchedule.Nodes[1].AiringAt = new DateTimeOffset(newDate).ToUnixTimeSeconds();

            Subject.Execute(new RefreshAiringScheduleCommand());

            _episode2.AirDateUtc.Should().Be(newDate);
            _episode2.DelayedUntilUtc.Should().Be(newDate);
            _special.AirDateUtc.Should().Be(Ep2);
            VerifyUpdated(_episode2);
        }

        [Test]
        public void should_not_flag_delay_for_a_small_shift()
        {
            _media.AiringSchedule.Nodes[1].AiringAt = new DateTimeOffset(Ep2.AddHours(23)).ToUnixTimeSeconds();

            Subject.Execute(new RefreshAiringScheduleCommand());

            _episode2.AirDateUtc.Should().Be(Ep2.AddHours(23));
            _episode2.DelayedUntilUtc.Should().BeNull();
        }

        [Test]
        public void should_not_write_when_nothing_changed()
        {
            Subject.Execute(new RefreshAiringScheduleCommand());

            Mocker.GetMock<IEpisodeService>().Verify(s => s.UpdateMany(It.IsAny<List<Episode>>()), Times.Never());
        }

        [Test]
        public void should_still_refresh_animeschedule_when_anilist_fails()
        {
            Mocker.GetMock<IAniListClient>().Setup(c => c.GetMediaBatch(It.IsAny<IEnumerable<int>>())).Throws(new AniListException("down"));

            Subject.Execute(new RefreshAiringScheduleCommand());

            ExceptionVerification.ExpectedWarns(1);
            Mocker.GetMock<IAnimeScheduleService>().Verify(s => s.Refresh(), Times.Once());
        }

        [Test]
        public void should_still_refresh_animeschedule_on_network_failure()
        {
            Mocker.GetMock<IAniListClient>().Setup(c => c.GetMediaBatch(It.IsAny<IEnumerable<int>>())).Throws(new System.Net.Http.HttpRequestException("network down"));

            Subject.Invoking(s => s.Execute(new RefreshAiringScheduleCommand())).Should().NotThrow();

            ExceptionVerification.ExpectedWarns(1);
            Mocker.GetMock<IAnimeScheduleService>().Verify(s => s.Refresh(), Times.Once());
        }

        [Test]
        public void should_clear_delay_when_air_date_moves_back_to_on_time()
        {
            _episode2.AirDateUtc = Ep2.AddDays(7);
            _episode2.DelayedUntilUtc = Ep2.AddDays(7);

            Subject.Execute(new RefreshAiringScheduleCommand());

            _episode2.AirDateUtc.Should().Be(Ep2);
            _episode2.DelayedUntilUtc.Should().BeNull();
            VerifyUpdated(_episode2);
        }

        [Test]
        public void should_skip_entries_without_anilist_id()
        {
            _series.AniListIds = new HashSet<int>();

            Subject.Execute(new RefreshAiringScheduleCommand());

            Mocker.GetMock<IAniListClient>().Verify(c => c.GetMediaBatch(It.IsAny<IEnumerable<int>>()), Times.Never());
        }
    }
}
