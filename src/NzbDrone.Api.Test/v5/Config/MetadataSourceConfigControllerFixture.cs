using System.Collections.Generic;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc;
using Moq;
using NUnit.Framework;
using NzbDrone.Core.Configuration;
using NzbDrone.Test.Common;
using Sonarr.Api.V5.Config;

namespace NzbDrone.Api.Test.v5.Config
{
    [TestFixture]
    public class MetadataSourceConfigControllerFixture : TestBase<MetadataSourceConfigController>
    {
        [SetUp]
        public void Setup()
        {
            Mocker.GetMock<IConfigService>().SetupGet(c => c.TitleLanguage).Returns(TitleLanguage.Native);
            Mocker.GetMock<IConfigService>().SetupGet(c => c.AniDbPassword).Returns("hunter2");
            Mocker.GetMock<IConfigService>().SetupGet(c => c.TmdbApiKey).Returns("tmdb-key");
            Mocker.GetMock<IConfigService>().SetupGet(c => c.AnimeScheduleToken).Returns(string.Empty);

            Subject.Url = new Mock<IUrlHelper>().Object;
        }

        [Test]
        public void should_mask_secrets_that_are_set_and_leave_empty_ones_empty()
        {
            var resource = Subject.GetConfig().Value;

            resource.TitleLanguage.Should().Be(TitleLanguage.Native);
            resource.AniDbPassword.Should().Be("********");
            resource.TmdbApiKey.Should().Be("********");
            resource.AnimeScheduleToken.Should().BeEmpty();
        }

        [Test]
        public void should_keep_stored_secret_when_mask_is_submitted_and_store_new_one()
        {
            Dictionary<string, object> saved = null;

            Mocker.GetMock<IConfigService>()
                  .Setup(c => c.SaveConfigDictionary(It.IsAny<Dictionary<string, object>>()))
                  .Callback<Dictionary<string, object>>(d => saved = d);

            Subject.SaveSettings(new MetadataSourceConfigResource
            {
                Id = 1,
                AniDbPassword = "********",
                TmdbApiKey = "new-key",
                AniDbUdpPort = 9791,
                CommunityDataUrl = string.Empty
            });

            saved["AniDbPassword"].Should().Be("hunter2");
            saved["TmdbApiKey"].Should().Be("new-key");
        }
    }
}
