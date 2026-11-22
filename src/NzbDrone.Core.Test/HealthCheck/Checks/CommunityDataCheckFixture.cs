using System.Collections.Generic;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Core.Community;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.HealthCheck;
using NzbDrone.Core.HealthCheck.Checks;
using NzbDrone.Core.Localization;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.HealthCheck.Checks
{
    [TestFixture]
    public class CommunityDataCheckFixture : CoreTest<CommunityDataCheck>
    {
        private void Given(string error, string url)
        {
            Mocker.GetMock<ICommunityDataService>().SetupGet(s => s.LastUpdateError).Returns(error);
            Mocker.GetMock<IConfigService>().SetupGet(c => c.CommunityDataUrl).Returns(url);
            Mocker.GetMock<ILocalizationService>()
                  .Setup(s => s.GetLocalizedString(It.IsAny<string>(), It.IsAny<Dictionary<string, object>>()))
                  .Returns("Some Warning Message");
        }

        [Test]
        public void should_warn_when_last_update_failed()
        {
            Given("boom", "https://example.test/");

            var result = Subject.Check();

            result.Type.Should().Be(HealthCheckResult.Warning);
            result.Reason.Should().Be(HealthCheckReason.CommunityDataOutdated);
        }

        [Test]
        public void should_be_ok_when_last_update_succeeded()
        {
            Given(null, "https://example.test/");

            Subject.Check().Type.Should().Be(HealthCheckResult.Ok);
        }

        [Test]
        public void should_be_ok_when_url_empty_even_with_stale_error()
        {
            Given("boom", string.Empty);

            Subject.Check().Type.Should().Be(HealthCheckResult.Ok);
        }
    }
}
