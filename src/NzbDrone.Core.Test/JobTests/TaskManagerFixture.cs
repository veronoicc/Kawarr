using System.Collections.Generic;
using System.Linq;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.Indexers;
using NzbDrone.Core.Jobs;
using NzbDrone.Core.Lifecycle;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.JobTests
{
    [TestFixture]
    public class TaskManagerFixture : CoreTest<TaskManager>
    {
        [TestCase(1, 5)]
        [TestCase(4, 5)]
        [TestCase(5, 5)]
        [TestCase(7, 7)]
        [TestCase(0, 0)]
        public void should_clamp_rss_interval_to_5(int configured, int expected)
        {
            Mocker.GetMock<IConfigService>().SetupGet(s => s.RssSyncInterval).Returns(configured);
            Mocker.GetMock<IConfigService>().SetupGet(s => s.BackupInterval).Returns(7);
            Mocker.GetMock<IScheduledTaskRepository>().Setup(s => s.All()).Returns(new List<ScheduledTask>());

            var saved = new List<ScheduledTask>();
            Mocker.GetMock<IScheduledTaskRepository>()
                  .Setup(s => s.Upsert(It.IsAny<ScheduledTask>()))
                  .Callback<ScheduledTask>(saved.Add);

            Subject.Handle(new ApplicationStartedEvent());

            saved.Single(t => t.TypeName == typeof(RssSyncCommand).FullName).Interval.Should().Be(expected);
        }
    }
}
