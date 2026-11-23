using System.Collections.Generic;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.HealthCheck;
using NzbDrone.Core.HealthCheck.Checks;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.Test.HealthCheck.Checks
{
    [TestFixture]
    public class AnimeScheduleNotConfiguredCheckFixture : CoreTest<AnimeScheduleNotConfiguredCheck>
    {
        private void Given(string token, params Series[] continuing)
        {
            Mocker.GetMock<IConfigService>().SetupGet(c => c.AnimeScheduleToken).Returns(token);
            Mocker.GetMock<ISeriesService>()
                  .Setup(s => s.GetSeriesByStatus(SeriesStatusType.Continuing))
                  .Returns(new List<Series>(continuing));
        }

        [Test]
        public void should_notice_when_token_empty_and_an_entry_is_continuing()
        {
            Given(string.Empty, new Series());

            var result = Subject.Check();

            result.Type.Should().Be(HealthCheckResult.Notice);
            result.Reason.Should().Be(HealthCheckReason.AnimeScheduleNotConfigured);
        }

        [Test]
        public void should_be_ok_when_token_is_set()
        {
            Given("token", new Series());

            Subject.Check().Type.Should().Be(HealthCheckResult.Ok);
        }

        [Test]
        public void should_be_ok_without_continuing_entries()
        {
            Given(string.Empty);

            Subject.Check().Type.Should().Be(HealthCheckResult.Ok);
        }
    }
}
