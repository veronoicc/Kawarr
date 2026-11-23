using System;
using System.Collections.Generic;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Core.Indexers;
using NzbDrone.Core.IndexerSearch;
using NzbDrone.Core.Jobs;
using NzbDrone.Core.Messaging.Commands;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.Test.IndexerSearchTests
{
    [TestFixture]
    public class SimulcastRssWindowServiceFixture : CoreTest<SimulcastRssWindowService>
    {
        private Episode _episode;
        private ScheduledTask _rssTask;
        private DateTime _queriedStart;
        private DateTime _queriedEnd;

        [SetUp]
        public void Setup()
        {
            _episode = new Episode { Monitored = true };
            _rssTask = new ScheduledTask
            {
                TypeName = typeof(RssSyncCommand).FullName,
                Interval = 15,
                LastStartTime = DateTime.UtcNow.AddHours(-1)
            };

            Mocker.GetMock<IEpisodeService>()
                  .Setup(s => s.EpisodesBetweenDates(It.IsAny<DateTime>(), It.IsAny<DateTime>(), false, true))
                  .Callback<DateTime, DateTime, bool, bool>((start, end, _, _) =>
                  {
                      _queriedStart = start;
                      _queriedEnd = end;
                  })
                  .Returns(() => new List<Episode> { _episode });

            Mocker.GetMock<ITaskManager>()
                  .Setup(s => s.GetAll())
                  .Returns(() => new List<ScheduledTask> { _rssTask });
        }

        private void VerifyQueued(Times times)
        {
            Mocker.GetMock<IManageCommandQueue>()
                  .Verify(v => v.Push(It.IsAny<RssSyncCommand>(), It.IsAny<CommandPriority>(), It.IsAny<CommandTrigger>()), times);
        }

        [TestCase(5)]
        [TestCase(15)]
        [TestCase(30)]
        public void should_queue_rss_sync_5_15_30_minutes_after_release(int minutes)
        {
            _episode.AvailableAtUtc = DateTime.UtcNow.AddMinutes(-minutes);

            Subject.Execute(new SimulcastRssWindowCommand());

            VerifyQueued(Times.Once());
        }

        [Test]
        public void should_not_queue_outside_windows()
        {
            _episode.AvailableAtUtc = DateTime.UtcNow.AddMinutes(-10);

            Subject.Execute(new SimulcastRssWindowCommand());

            VerifyQueued(Times.Never());
        }

        [Test]
        public void should_not_queue_when_last_sync_recent()
        {
            _episode.AvailableAtUtc = DateTime.UtcNow.AddMinutes(-15);
            _rssTask.LastStartTime = DateTime.UtcNow.AddMinutes(-2);

            Subject.Execute(new SimulcastRssWindowCommand());

            VerifyQueued(Times.Never());
        }

        [Test]
        public void should_select_candidates_by_available_time_regardless_of_streaming_delay()
        {
            // A day-long streaming delay puts the JST air date far outside any window around now; selection must use AvailableAtUtc.
            _episode.AirDateUtc = DateTime.UtcNow.AddHours(-24).AddMinutes(-15);
            _episode.AvailableAtUtc = DateTime.UtcNow.AddMinutes(-15);

            Subject.Execute(new SimulcastRssWindowCommand());

            _queriedEnd.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromSeconds(5));
            _queriedStart.Should().BeCloseTo(DateTime.UtcNow.AddMinutes(-31), TimeSpan.FromSeconds(5));
            VerifyQueued(Times.Once());
        }

        [Test]
        public void should_not_queue_when_rss_disabled()
        {
            _episode.AvailableAtUtc = DateTime.UtcNow.AddMinutes(-15);
            _rssTask.Interval = 0;

            Subject.Execute(new SimulcastRssWindowCommand());

            VerifyQueued(Times.Never());
        }
    }
}
