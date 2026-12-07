using System;
using System.Collections.Generic;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.Configuration.Events;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Core.Tv;
using NzbDrone.Core.Tv.Events;

namespace NzbDrone.Core.Test.TvTests
{
    [TestFixture]
    public class EpisodeAvailabilityFixture
    {
        private static readonly DateTime Air = new DateTime(2025, 1, 5, 15, 0, 0, DateTimeKind.Utc);
        private static readonly DateTime Stream = Air.AddMinutes(90);
        private static readonly DateTime Dub = Air.AddDays(7);

        private static DateTime? Available(AudioPreference preference, DateTime? air, DateTime? stream, DateTime? dub, int delay = 60)
        {
            var episode = new Episode { AirDateUtc = air, StreamAirDateUtc = stream, DubAirDateUtc = dub };

            return EpisodeAvailability.GetAvailableAtUtc(episode, new Series { AudioPreference = preference }, delay);
        }

        [TestCase(AudioPreference.Default)]
        [TestCase(AudioPreference.Original)]
        [TestCase(AudioPreference.DualAudio)]
        public void should_prefer_stream_time_over_dub_and_air_time_unless_dub_preferred(AudioPreference preference)
        {
            Available(preference, Air, Stream, Dub).Should().Be(Stream);
        }

        [TestCase(AudioPreference.Default)]
        [TestCase(AudioPreference.Original)]
        [TestCase(AudioPreference.DualAudio)]
        public void should_add_streaming_delay_to_air_time_without_stream_time(AudioPreference preference)
        {
            Available(preference, Air, null, Dub, 60).Should().Be(Air.AddMinutes(60));
        }

        [Test]
        public void should_use_delayed_until_when_later_than_computed_time()
        {
            var episode = new Episode { AirDateUtc = Air, StreamAirDateUtc = Stream, DelayedUntilUtc = Air.AddDays(7) };

            EpisodeAvailability.GetAvailableAtUtc(episode, new Series(), 60).Should().Be(Air.AddDays(7));
        }

        [Test]
        public void should_ignore_delayed_until_when_earlier_than_computed_time()
        {
            var episode = new Episode { AirDateUtc = Air, StreamAirDateUtc = Stream, DelayedUntilUtc = Air.AddMinutes(10) };

            EpisodeAvailability.GetAvailableAtUtc(episode, new Series(), 60).Should().Be(Stream);
        }

        [Test]
        public void should_use_delayed_until_without_any_other_time()
        {
            var episode = new Episode { DelayedUntilUtc = Air };

            EpisodeAvailability.GetAvailableAtUtc(episode, new Series(), 60).Should().Be(Air);
        }

        [Test]
        public void should_not_add_delay_when_delay_is_zero()
        {
            Available(AudioPreference.Default, Air, null, null, 0).Should().Be(Air);
        }

        [Test]
        public void should_use_dub_time_for_dub_preference()
        {
            Available(AudioPreference.Dub, Air, Stream, Dub).Should().Be(Dub);
        }

        [Test]
        public void should_fall_back_to_stream_time_for_dub_preference_without_dub_time()
        {
            Available(AudioPreference.Dub, Air, Stream, null).Should().Be(Stream);
        }

        [Test]
        public void should_fall_back_to_air_time_for_dub_preference_without_dub_or_stream_time()
        {
            Available(AudioPreference.Dub, Air, null, null).Should().Be(Air);
        }

        [Test]
        public void should_use_stream_time_without_air_time()
        {
            Available(AudioPreference.Default, null, Stream, null).Should().Be(Stream);
        }

        [TestCase(AudioPreference.Default)]
        [TestCase(AudioPreference.Dub)]
        public void should_be_null_without_any_time(AudioPreference preference)
        {
            Available(preference, null, null, null).Should().BeNull();
        }

        [TestCase(-1, true)]
        [TestCase(1, false)]
        public void has_aired_should_use_available_time_when_anidb_has_no_air_date(int availableInDays, bool expected)
        {
            var episode = new Episode { AvailableAtUtc = DateTime.UtcNow.AddDays(availableInDays), Monitored = true, EpisodeType = AniDbEpisodeType.Regular };

            EpisodeAvailability.HasAired(episode, new Series { Status = SeriesStatusType.Continuing }, DateTime.UtcNow).Should().Be(expected);
        }

        [Test]
        public void has_aired_should_prefer_anidb_air_date_over_available_time()
        {
            var episode = new Episode { AirDateUtc = DateTime.UtcNow.AddDays(-1), AvailableAtUtc = DateTime.UtcNow.AddDays(1) };

            EpisodeAvailability.HasAired(episode, new Series { Status = SeriesStatusType.Continuing }, DateTime.UtcNow).Should().BeTrue();
        }

        [TestCase(SeriesStatusType.Ended, true, AniDbEpisodeType.Regular, true)]
        [TestCase(SeriesStatusType.Continuing, true, AniDbEpisodeType.Regular, false)]
        [TestCase(SeriesStatusType.Ended, false, AniDbEpisodeType.Regular, false)]
        [TestCase(SeriesStatusType.Ended, true, AniDbEpisodeType.Special, false)]
        public void has_aired_should_count_undated_episodes_only_for_monitored_regular_episodes_of_ended_series(SeriesStatusType status, bool monitored, AniDbEpisodeType type, bool expected)
        {
            var episode = new Episode { Monitored = monitored, EpisodeType = type };

            EpisodeAvailability.HasAired(episode, new Series { Status = status }, DateTime.UtcNow).Should().Be(expected);
        }

        [TestCase(23, true)]
        [TestCase(25, false)]
        public void has_aired_or_airs_soon_should_allow_a_day_ahead_for_dated_episodes(int hoursAhead, bool expected)
        {
            var episode = new Episode { AirDateUtc = DateTime.UtcNow.AddHours(hoursAhead) };

            EpisodeAvailability.HasAiredOrAirsSoon(episode, new Series { Status = SeriesStatusType.Continuing }, DateTime.UtcNow).Should().Be(expected);
        }
    }

    [TestFixture]
    public class EpisodeAvailabilityServiceFixture : CoreTest<EpisodeAvailabilityService>
    {
        private static readonly DateTime Air = new DateTime(2025, 1, 5, 15, 0, 0, DateTimeKind.Utc);

        private Series _series;
        private Episode _episode;

        [SetUp]
        public void Setup()
        {
            _series = new Series { Id = 1, AudioPreference = AudioPreference.Default };
            _episode = new Episode { SeriesId = 1, AirDateUtc = Air, DubAirDateUtc = Air.AddDays(7), AvailableAtUtc = Air.AddMinutes(60) };

            Mocker.GetMock<IConfigService>().SetupGet(c => c.StreamingDelayMinutes).Returns(60);
            Mocker.GetMock<ISeriesRepository>().Setup(r => r.All()).Returns(new List<Series> { _series });
            Mocker.GetMock<IEpisodeRepository>().Setup(r => r.GetEpisodes(1)).Returns(new List<Episode> { _episode });
        }

        private void VerifyWritten(Times times)
        {
            Mocker.GetMock<IEpisodeRepository>()
                  .Verify(r => r.SetFields(It.IsAny<IList<Episode>>(), It.IsAny<System.Linq.Expressions.Expression<Func<Episode, object>>[]>()), times);
        }

        [Test]
        public void should_stamp_episodes_in_memory()
        {
            Subject.Stamp(_series, new[] { _episode });

            _episode.AvailableAtUtc.Should().Be(Air.AddMinutes(60));
        }

        [Test]
        public void should_restamp_when_audio_preference_changes()
        {
            var old = new Series { Id = 1, AudioPreference = AudioPreference.Default };

            _series.AudioPreference = AudioPreference.Dub;

            Subject.Handle(new SeriesEditedEvent(_series, old));

            _episode.AvailableAtUtc.Should().Be(Air.AddDays(7));
            VerifyWritten(Times.Once());
        }

        [Test]
        public void should_not_write_when_audio_preference_is_unchanged()
        {
            Subject.Handle(new SeriesEditedEvent(_series, new Series { Id = 1, AudioPreference = AudioPreference.Default }));

            VerifyWritten(Times.Never());
        }

        [Test]
        public void should_restamp_when_streaming_delay_changes()
        {
            Subject.Handle(new ConfigSavedEvent());
            VerifyWritten(Times.Never());

            Mocker.GetMock<IConfigService>().SetupGet(c => c.StreamingDelayMinutes).Returns(120);

            Subject.Handle(new ConfigSavedEvent());

            _episode.AvailableAtUtc.Should().Be(Air.AddMinutes(120));
            VerifyWritten(Times.Once());
        }

        [Test]
        public void should_not_scan_again_when_streaming_delay_is_unchanged()
        {
            Subject.Handle(new ConfigSavedEvent());
            Subject.Handle(new ConfigSavedEvent());

            Mocker.GetMock<ISeriesRepository>().Verify(r => r.All(), Times.Once());
        }
    }
}
