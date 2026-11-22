using System;
using System.Collections.Generic;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.DecisionEngine;
using NzbDrone.Core.DecisionEngine.Specifications;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.Test.DecisionEngineTests
{
    [TestFixture]
    public class GroupConsistencySpecificationFixture : CoreTest<GroupConsistencySpecification>
    {
        private Series _series;
        private RemoteEpisode _remoteEpisode;

        [SetUp]
        public void Setup()
        {
            _series = new Series { Id = 1, Status = SeriesStatusType.Continuing };

            Mocker.GetMock<IConfigService>().SetupGet(s => s.GroupFallbackHours).Returns(48);

            Mocker.GetMock<IEpisodeService>()
                  .Setup(s => s.EpisodesWithFiles(1))
                  .Returns(new List<Episode> { GivenFile(1, "SubsPlease"), GivenFile(2, "SubsPlease") });

            GivenRelease("Erai-raws", hoursSinceAir: 1);
        }

        private static Episode GivenFile(int number, string group)
        {
            return new Episode
            {
                EpisodeNumber = number,
                EpisodeType = AniDbEpisodeType.Regular,
                EpisodeFileId = number,
                EpisodeFile = new EpisodeFile { ReleaseGroup = group }
            };
        }

        private void GivenRelease(string group, double hoursSinceAir)
        {
            _remoteEpisode = new RemoteEpisode
            {
                Series = _series,
                ParsedEpisodeInfo = new ParsedEpisodeInfo { ReleaseGroup = group },
                Episodes = new List<Episode>
                {
                    new Episode { EpisodeNumber = 3, EpisodeType = AniDbEpisodeType.Regular, AirDateUtc = DateTime.UtcNow.AddHours(-hoursSinceAir) }
                }
            };
        }

        [Test]
        public void should_reject_other_group_within_fallback_window()
        {
            var decision = Subject.IsSatisfiedBy(_remoteEpisode, new());

            decision.Accepted.Should().BeFalse();
            decision.Reason.Should().Be(DownloadRejectionReason.GroupConsistency);
            decision.Message.Should().Contain("SubsPlease");
        }

        [Test]
        public void should_accept_other_group_after_fallback_and_flag_stalled()
        {
            GivenRelease("Erai-raws", hoursSinceAir: 49);

            Subject.IsSatisfiedBy(_remoteEpisode, new()).Accepted.Should().BeTrue();

            _series.GroupStalled.Should().BeTrue();
            Mocker.GetMock<ISeriesService>().Verify(s => s.UpdateSeries(_series, false, false), Times.Once());
        }

        [Test]
        public void should_not_write_series_when_already_stalled()
        {
            _series.GroupStalled = true;
            GivenRelease("Erai-raws", hoursSinceAir: 49);

            Subject.IsSatisfiedBy(_remoteEpisode, new()).Accepted.Should().BeTrue();

            Mocker.GetMock<ISeriesService>().Verify(s => s.UpdateSeries(It.IsAny<Series>(), It.IsAny<bool>(), It.IsAny<bool>()), Times.Never());
        }

        [Test]
        public void should_accept_when_no_established_group()
        {
            Mocker.GetMock<IEpisodeService>()
                  .Setup(s => s.EpisodesWithFiles(1))
                  .Returns(new List<Episode> { GivenFile(1, "SubsPlease"), GivenFile(2, "Erai-raws") });

            Subject.IsSatisfiedBy(_remoteEpisode, new()).Accepted.Should().BeTrue();
            _series.GroupStalled.Should().BeFalse();
        }

        [Test]
        public void should_clear_stalled_when_group_returns()
        {
            _series.GroupStalled = true;
            GivenRelease("subsplease", hoursSinceAir: 1);

            Subject.IsSatisfiedBy(_remoteEpisode, new()).Accepted.Should().BeTrue();

            _series.GroupStalled.Should().BeFalse();
            Mocker.GetMock<ISeriesService>().Verify(s => s.UpdateSeries(_series, false, false), Times.Once());
        }

        [Test]
        public void should_not_touch_flag_when_all_episodes_already_have_files()
        {
            GivenRelease("Erai-raws", hoursSinceAir: 49);
            _remoteEpisode.Episodes[0].EpisodeFileId = 5;

            Subject.IsSatisfiedBy(_remoteEpisode, new()).Accepted.Should().BeTrue();

            _series.GroupStalled.Should().BeFalse();
            Mocker.GetMock<ISeriesService>().Verify(s => s.UpdateSeries(It.IsAny<Series>(), It.IsAny<bool>(), It.IsAny<bool>()), Times.Never());
        }

        [Test]
        public void should_use_latest_consecutive_pair_as_established_group_despite_fallback_file()
        {
            Mocker.GetMock<IEpisodeService>()
                  .Setup(s => s.EpisodesWithFiles(1))
                  .Returns(new List<Episode> { GivenFile(1, "SubsPlease"), GivenFile(2, "SubsPlease"), GivenFile(3, "Erai-raws") });

            var decision = Subject.IsSatisfiedBy(_remoteEpisode, new());

            decision.Accepted.Should().BeFalse();
            decision.Message.Should().Contain("SubsPlease");
        }

        [Test]
        public void should_clear_stalled_when_established_group_returns_after_fallback_file()
        {
            Mocker.GetMock<IEpisodeService>()
                  .Setup(s => s.EpisodesWithFiles(1))
                  .Returns(new List<Episode> { GivenFile(1, "SubsPlease"), GivenFile(2, "SubsPlease"), GivenFile(3, "Erai-raws") });
            _series.GroupStalled = true;
            GivenRelease("SubsPlease", hoursSinceAir: 1);

            Subject.IsSatisfiedBy(_remoteEpisode, new()).Accepted.Should().BeTrue();

            _series.GroupStalled.Should().BeFalse();
            Mocker.GetMock<ISeriesService>().Verify(s => s.UpdateSeries(_series, false, false), Times.Once());
        }
    }
}
