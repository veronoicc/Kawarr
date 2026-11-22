using System;
using System.Collections.Generic;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Http;
using NzbDrone.Core.Messaging.Events;
using NzbDrone.Core.MetadataSource;
using NzbDrone.Core.MetadataSource.AniDb;
using NzbDrone.Core.MetadataSource.Mappings;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.MetadataSource
{
    [TestFixture]
    public class AniDbTitlesHardeningFixture : CoreTest<AniDbTitlesService>
    {
        [Test]
        public void should_rate_limit_titles_requests_and_publish_event_on_failure()
        {
            var requests = new List<HttpRequest>();

            Mocker.GetMock<IHttpClient>()
                  .Setup(c => c.Execute(It.IsAny<HttpRequest>()))
                  .Returns<HttpRequest>(r =>
                  {
                      requests.Add(r);
                      throw new InvalidOperationException("down");
                  });

            Subject.UpdateIfStale();

            requests.Should().HaveCount(2);
            requests.Should().OnlyContain(r => r.RateLimitKey == "anidb-titles" && r.RateLimit == TimeSpan.FromSeconds(1));
            Mocker.GetMock<IEventAggregator>().Verify(e => e.PublishEvent(It.IsAny<ReferenceDataUpdatedEvent>()), Times.Once());
            ExceptionVerification.ExpectedWarns(2);
        }
    }

    [TestFixture]
    public class AnimeMappingHardeningFixture : CoreTest<AnimeMappingService>
    {
        [Test]
        public void should_rate_limit_downloads_and_publish_event()
        {
            var requests = new List<HttpRequest>();

            Mocker.GetMock<IHttpClient>()
                  .Setup(c => c.Execute(It.IsAny<HttpRequest>()))
                  .Returns<HttpRequest>(r =>
                  {
                      requests.Add(r);
                      return new HttpResponse(r, new HttpHeader(), "[]");
                  });

            Subject.UpdateIfStale();

            requests.Should().NotBeEmpty();
            requests.Should().OnlyContain(r => r.RateLimitKey == "github-raw" && r.RateLimit == TimeSpan.FromSeconds(1));
            Mocker.GetMock<IEventAggregator>().Verify(e => e.PublishEvent(It.IsAny<ReferenceDataUpdatedEvent>()), Times.Once());
            ExceptionVerification.ExpectedWarns(1);
        }
    }

    [TestFixture]
    public class AniDbHttpClientEventFixture : CoreTest<AniDbHttpClient>
    {
        [Test]
        public void should_publish_event_when_ban_is_recorded()
        {
            Mocker.GetMock<IHttpClient>()
                  .Setup(c => c.Execute(It.IsAny<HttpRequest>()))
                  .Returns<HttpRequest>(r => new HttpResponse(r, new HttpHeader(), "<error>Banned</error>"));

            Action act = () => Subject.GetAnimeXml(1);

            act.Should().Throw<AniDbBannedException>();
            Mocker.GetMock<IEventAggregator>().Verify(e => e.PublishEvent(It.IsAny<ReferenceDataUpdatedEvent>()), Times.Once());
            ExceptionVerification.ExpectedWarns(1);
        }
    }
}
