using System;
using System.Collections.Generic;
using System.Linq;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Http;
using NzbDrone.Core.Community;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.Lifecycle;
using NzbDrone.Core.Messaging.Commands;
using NzbDrone.Core.Messaging.Events;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.Community
{
    [TestFixture]
    public class CommunityDataServiceFixture : CoreTest<CommunityDataService>
    {
        private const string BaseUrl = "https://example.test/data/";
        private const string BadUrl = BaseUrl + "bad-releases.json";
        private const string OrdersUrl = BaseUrl + "watch-orders.json";

        private Dictionary<string, CommunityDataEntry> _stored;
        private Dictionary<string, Func<string>> _remote;
        private List<HttpRequest> _requests;
        private string _configuredUrl;

        [SetUp]
        public void Setup()
        {
            _stored = new Dictionary<string, CommunityDataEntry>();
            _requests = new List<HttpRequest>();
            _configuredUrl = BaseUrl;
            _remote = new Dictionary<string, Func<string>>
            {
                [BadUrl] = () => ReadAllText("Files/Community/bad-releases.json"),
                [OrdersUrl] = () => ReadAllText("Files/Community/watch-orders.json"),
                ["https://other.test/bad-releases.json"] = () => "{\"version\":1,\"groups\":[\"OtherGroup\"],\"titlePatterns\":[],\"infoHashes\":[]}",
                ["https://other.test/watch-orders.json"] = () => "{\"version\":1,\"orders\":[]}"
            };

            Mocker.GetMock<IConfigService>().SetupGet(c => c.CommunityDataUrl).Returns(() => _configuredUrl);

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

        private void MakeStale() => _stored.Values.ToList().ForEach(e => e.FetchedAt = DateTime.UtcNow.AddDays(-2));

        [Test]
        public void should_download_validate_and_store_both_files()
        {
            Subject.UpdateIfStale();

            _stored.Keys.Should().BeEquivalentTo(BadUrl, OrdersUrl);
            Subject.LastUpdateError.Should().BeNull();
            Subject.GetBadReleases().Groups.Should().Equal("BadGroup");
            Subject.GetWatchOrders().Single().AniDbIds.Should().Equal(9541, 10944);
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
        public void should_refetch_within_24h_on_manual_trigger()
        {
            Subject.UpdateIfStale();

            Subject.Execute(new RefreshCommunityDataCommand { Trigger = CommandTrigger.Manual });

            _requests.Should().HaveCount(4);
        }

        [Test]
        public void should_not_refetch_within_24h_on_scheduled_trigger()
        {
            Subject.UpdateIfStale();

            Subject.Execute(new RefreshCommunityDataCommand { Trigger = CommandTrigger.Unspecified });

            _requests.Should().HaveCount(2);
        }

        [Test]
        public void should_add_trailing_slash_to_url()
        {
            _configuredUrl = "https://example.test/data";

            Subject.UpdateIfStale();

            _requests.Select(r => r.Url.FullUri).Should().BeEquivalentTo(BadUrl, OrdersUrl);
            Subject.GetBadReleases().Groups.Should().Equal("BadGroup");
        }

        [Test]
        public void should_drop_old_lists_immediately_when_url_changes()
        {
            Subject.UpdateIfStale();
            Subject.GetBadReleases().Groups.Should().Equal("BadGroup");

            _configuredUrl = "https://other.test/";

            Subject.GetBadReleases().Groups.Should().BeEmpty();
            Subject.GetWatchOrders().Should().BeNull();

            Subject.UpdateIfStale();

            Subject.GetBadReleases().Groups.Should().Equal("OtherGroup");
        }

        [Test]
        public void should_keep_last_good_data_on_invalid_json()
        {
            Subject.UpdateIfStale();
            var good = _stored[BadUrl].Json;
            MakeStale();

            _remote[BadUrl] = () => "{ not json";
            _remote[OrdersUrl] = () => "{\"version\":1,\"orders\":\"nope\"}";

            Subject.UpdateIfStale();

            _stored[BadUrl].Json.Should().Be(good);
            _stored[OrdersUrl].Json.Should().Contain("attack-on-titan-true-route");
            Subject.GetBadReleases().Groups.Should().Equal("BadGroup");
            Subject.GetWatchOrders().Should().HaveCount(1);
            Subject.LastUpdateError.Should().NotBeNullOrEmpty();
            Mocker.GetMock<IEventAggregator>().Verify(e => e.PublishEvent(It.IsAny<CommunityDataUpdatedEvent>()), Times.Exactly(2));
            ExceptionVerification.ExpectedWarns(2);
        }

        [Test]
        public void should_keep_last_good_data_when_required_keys_are_missing()
        {
            Subject.UpdateIfStale();
            MakeStale();

            _remote[BadUrl] = () => "{\"version\":1}";
            _remote[OrdersUrl] = () => "{\"version\":1}";

            Subject.UpdateIfStale();

            Subject.GetBadReleases().Groups.Should().Equal("BadGroup");
            Subject.GetWatchOrders().Should().HaveCount(1);
            Subject.LastUpdateError.Should().NotBeNullOrEmpty();
            ExceptionVerification.ExpectedWarns(2);
        }

        [Test]
        public void should_keep_last_good_data_when_download_fails()
        {
            Subject.UpdateIfStale();
            MakeStale();
            _remote[BadUrl] = () => throw new System.Net.WebException("down");

            Subject.UpdateIfStale();

            Subject.GetBadReleases().Groups.Should().Equal("BadGroup");
            Subject.LastUpdateError.Should().Contain("down");
            ExceptionVerification.ExpectedWarns(1);
        }

        [Test]
        public void should_reject_unknown_version()
        {
            _remote[BadUrl] = () => "{\"version\":2,\"groups\":[\"X\"],\"titlePatterns\":[],\"infoHashes\":[]}";

            Subject.UpdateIfStale();

            _stored.Should().NotContainKey(BadUrl);
            Subject.GetBadReleases().Groups.Should().BeEmpty();
            Subject.LastUpdateError.Should().Contain("version");
            ExceptionVerification.ExpectedWarns(1);
        }

        [Test]
        public void should_disable_when_url_empty()
        {
            _configuredUrl = string.Empty;

            Subject.UpdateIfStale();

            _requests.Should().BeEmpty();
            Subject.GetBadReleases().Groups.Should().BeEmpty();
            Subject.GetWatchOrders().Should().BeEmpty();
            Subject.LastUpdateError.Should().BeNull();
        }

        [Test]
        public void should_queue_refresh_on_startup_when_no_data_for_current_url()
        {
            Subject.Handle(new ApplicationStartedEvent());

            Mocker.GetMock<IManageCommandQueue>().Verify(q => q.Push(It.IsAny<RefreshCommunityDataCommand>(), It.IsAny<CommandPriority>(), It.IsAny<CommandTrigger>()), Times.Once());
        }

        [Test]
        public void should_not_queue_refresh_on_startup_when_data_exists_or_disabled()
        {
            Subject.UpdateIfStale();
            Subject.Handle(new ApplicationStartedEvent());

            _configuredUrl = string.Empty;
            Subject.Handle(new ApplicationStartedEvent());

            Mocker.GetMock<IManageCommandQueue>().Verify(q => q.Push(It.IsAny<RefreshCommunityDataCommand>(), It.IsAny<CommandPriority>(), It.IsAny<CommandTrigger>()), Times.Never());
        }
    }
}
