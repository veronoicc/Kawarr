using System;
using System.Collections.Generic;
using System.Linq;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Http;
using NzbDrone.Core.Community;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.Messaging.Events;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.Community
{
    [TestFixture]
    public class CommunityDataServiceFixture : CoreTest<CommunityDataService>
    {
        private const string BaseUrl = "https://example.test/data/";

        private Dictionary<string, CommunityDataEntry> _stored;
        private Dictionary<string, Func<string>> _remote;
        private List<HttpRequest> _requests;

        [SetUp]
        public void Setup()
        {
            _stored = new Dictionary<string, CommunityDataEntry>();
            _requests = new List<HttpRequest>();
            _remote = new Dictionary<string, Func<string>>
            {
                [BaseUrl + "bad-releases.json"] = () => ReadAllText("Files/Community/bad-releases.json"),
                [BaseUrl + "watch-orders.json"] = () => ReadAllText("Files/Community/watch-orders.json")
            };

            Mocker.GetMock<IConfigService>().SetupGet(c => c.CommunityDataUrl).Returns(BaseUrl);

            Mocker.GetMock<ICommunityDataRepository>()
                  .Setup(r => r.FindByKey(It.IsAny<string>()))
                  .Returns<string>(k => _stored.GetValueOrDefault(k));

            Mocker.GetMock<ICommunityDataRepository>()
                  .Setup(r => r.UpsertByKey(It.IsAny<CommunityDataEntry>()))
                  .Callback<CommunityDataEntry>(e => _stored[e.Key] = e);

            Mocker.GetMock<IHttpClient>()
                  .Setup(c => c.Execute(It.IsAny<HttpRequest>()))
                  .Returns<HttpRequest>(r =>
                  {
                      _requests.Add(r);
                      return new HttpResponse(r, new HttpHeader(), _remote[r.Url.FullUri]());
                  });
        }

        [Test]
        public void should_download_validate_and_store_both_files()
        {
            Subject.UpdateIfStale();

            _stored.Keys.Should().BeEquivalentTo("bad-releases", "watch-orders");
            Subject.LastUpdateError.Should().BeNull();
            Subject.GetBadReleases().Groups.Should().Equal("BadGroup");
            Subject.GetWatchOrders().Single().AniDbIds.Should().Equal(7525, 9134);
            _requests.Should().OnlyContain(r => r.RateLimitKey == "github-raw" && r.RateLimit == TimeSpan.FromSeconds(1));
            Mocker.GetMock<IEventAggregator>().Verify(e => e.PublishEvent(It.IsAny<CommunityDataUpdatedEvent>()), Times.Once());
        }

        [Test]
        public void should_not_download_again_within_24h()
        {
            Subject.UpdateIfStale();
            Subject.UpdateIfStale();

            _requests.Should().HaveCount(2);
        }

        [Test]
        public void should_keep_last_good_data_on_invalid_json()
        {
            Subject.UpdateIfStale();
            var good = _stored["bad-releases"].Json;
            _stored.Values.ToList().ForEach(e => e.FetchedAt = DateTime.UtcNow.AddDays(-2));

            _remote[BaseUrl + "bad-releases.json"] = () => "{ not json";
            _remote[BaseUrl + "watch-orders.json"] = () => "{\"version\":1,\"orders\":\"nope\"}";

            Subject.UpdateIfStale();

            _stored["bad-releases"].Json.Should().Be(good);
            _stored["watch-orders"].Json.Should().Contain("oreimo-true-route");
            Subject.GetBadReleases().Groups.Should().Equal("BadGroup");
            Subject.GetWatchOrders().Should().HaveCount(1);
            Subject.LastUpdateError.Should().NotBeNullOrEmpty();
            Mocker.GetMock<IEventAggregator>().Verify(e => e.PublishEvent(It.IsAny<CommunityDataUpdatedEvent>()), Times.Exactly(2));
            ExceptionVerification.ExpectedWarns(2);
        }

        [Test]
        public void should_keep_last_good_data_when_download_fails()
        {
            Subject.UpdateIfStale();
            _stored.Values.ToList().ForEach(e => e.FetchedAt = DateTime.UtcNow.AddDays(-2));
            _remote[BaseUrl + "bad-releases.json"] = () => throw new System.Net.WebException("down");

            Subject.UpdateIfStale();

            Subject.GetBadReleases().Groups.Should().Equal("BadGroup");
            Subject.LastUpdateError.Should().Contain("down");
            ExceptionVerification.ExpectedWarns(1);
        }

        [Test]
        public void should_reject_unknown_version()
        {
            _remote[BaseUrl + "bad-releases.json"] = () => "{\"version\":2,\"groups\":[\"X\"],\"titlePatterns\":[],\"infoHashes\":[]}";

            Subject.UpdateIfStale();

            _stored.Should().NotContainKey("bad-releases");
            Subject.GetBadReleases().Groups.Should().BeEmpty();
            Subject.LastUpdateError.Should().Contain("version");
            ExceptionVerification.ExpectedWarns(1);
        }

        [Test]
        public void should_disable_when_url_empty()
        {
            Mocker.GetMock<IConfigService>().SetupGet(c => c.CommunityDataUrl).Returns(string.Empty);

            Subject.UpdateIfStale();

            _requests.Should().BeEmpty();
            Subject.GetBadReleases().Groups.Should().BeEmpty();
            Subject.GetWatchOrders().Should().BeEmpty();
            Subject.LastUpdateError.Should().BeNull();
        }
    }
}
