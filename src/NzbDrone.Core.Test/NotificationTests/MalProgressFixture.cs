using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Text;
using FluentAssertions;
using Moq;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using NzbDrone.Common.Http;
using NzbDrone.Common.Serializer;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.MetadataSource.Mappings;
using NzbDrone.Core.Notifications;
using NzbDrone.Core.Notifications.MalProgress;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Core.Tv;
using MalProgressNotification = NzbDrone.Core.Notifications.MalProgress.MalProgress;

namespace NzbDrone.Core.Test.NotificationTests
{
    [TestFixture]
    public class MalProgressFixture : CoreTest<MalProgressNotification>
    {
        private readonly List<HttpRequest> _requests = new();
        private MalProgressSettings _settings;
        private string _listStatus;
        private Series _series;

        [SetUp]
        public void Setup()
        {
            _requests.Clear();
            _listStatus = @"{""status"":""watching"",""num_episodes_watched"":2}";
            _series = new Series { AniDbId = 10, Title = "Attack on Titan", EpisodeCount = 12, MalIds = new HashSet<int> { 16498 } };
            _settings = new MalProgressSettings { AccessToken = "tok", RefreshToken = "refresh", Expires = DateTime.UtcNow.AddHours(1) };

            Subject.Definition = new NotificationDefinition { Id = 7, Settings = _settings };
            Mocker.GetMock<IConfigService>().SetupGet(c => c.MalClientId).Returns("client-123");

            Mocker.GetMock<IHttpClient>()
                  .Setup(c => c.Execute(It.IsAny<HttpRequest>()))
                  .Returns<HttpRequest>(r =>
                  {
                      _requests.Add(r);

                      var content = r.Url.ToString().Contains("/oauth2/token")
                          ? @"{""access_token"":""new-tok"",""refresh_token"":""new-refresh"",""expires_in"":3600}"
                          : $@"{{""my_list_status"":{_listStatus}}}";

                      return new HttpResponse(r, new HttpHeader(), content, HttpStatusCode.OK);
                  });
        }

        private string Content(int index) => Encoding.UTF8.GetString(_requests[index].ContentData);

        [Test]
        public void should_patch_my_list_status_with_watched_episodes_and_status()
        {
            Subject.UpdateProgress(_series, 3, false);

            _requests.Should().HaveCount(2);
            _requests[0].Method.Should().Be(HttpMethod.Get);
            _requests[0].Url.ToString().Should().Contain("/v2/anime/16498").And.Contain("fields=my_list_status");

            var patch = _requests[1];
            patch.Method.Should().Be(HttpMethod.Patch);
            patch.Url.ToString().Should().Contain("https://api.myanimelist.net/v2/anime/16498/my_list_status");
            patch.Headers["Authorization"].Should().Be("Bearer tok");
            patch.Headers.ContentType.Should().Be("application/x-www-form-urlencoded");
            patch.RateLimitKey.Should().Be("mal");
            Content(1).Should().Be("num_watched_episodes=3&status=watching");
        }

        [Test]
        public void should_send_completed_at_episode_count()
        {
            Subject.UpdateProgress(_series, 12, true);

            Content(1).Should().Be("num_watched_episodes=12&status=completed");
        }

        [Test]
        public void should_not_lower_remote_progress()
        {
            _listStatus = @"{""status"":""watching"",""num_episodes_watched"":5}";

            Subject.UpdateProgress(_series, 3, false);

            _requests.Should().HaveCount(1);
        }

        [Test]
        public void should_find_the_anime_id_through_the_mapping()
        {
            _series.MalIds.Clear();
            Mocker.GetMock<IAnimeMappingService>().Setup(m => m.FindByAniDbId(10)).Returns(new AnimeIdMapping { AniDbId = 10, MalId = 31 });

            Subject.UpdateProgress(_series, 3, false);

            _requests[1].Url.ToString().Should().Contain("/v2/anime/31/my_list_status");
        }

        [Test]
        public void should_refresh_an_expired_token_and_store_it()
        {
            _settings.Expires = DateTime.UtcNow.AddMinutes(-1);

            Subject.UpdateProgress(_series, 3, false);

            _requests[0].Method.Should().Be(HttpMethod.Post);
            _requests[0].Url.ToString().Should().Be("https://myanimelist.net/v1/oauth2/token");
            Content(0).Should().Be("client_id=client-123&grant_type=refresh_token&refresh_token=refresh");
            _requests[2].Headers["Authorization"].Should().Be("Bearer new-tok");

            _settings.RefreshToken.Should().Be("new-refresh");
            Mocker.GetMock<INotificationRepository>().Verify(r => r.UpdateSettings(It.IsAny<NotificationDefinition>()), Times.Once());
        }

        [Test]
        public void should_start_pkce_oauth_with_the_verifier_as_plain_challenge()
        {
            var result = JObject.Parse(Subject.RequestAction("startOAuth", new Dictionary<string, string> { { "callbackUrl", "http://kawarr/oauth.html" } }).ToJson());

            var verifier = result.Value<string>("codeVerifier");
            verifier.Length.Should().BeInRange(43, 128);

            var url = result.Value<string>("oauthUrl");
            url.Should().StartWith("https://myanimelist.net/v1/oauth2/authorize?response_type=code&client_id=client-123");
            url.Should().Contain($"code_challenge={verifier}").And.Contain("code_challenge_method=plain");
            url.Should().Contain("redirect_uri=http%3A%2F%2Fkawarr%2Foauth.html");
        }

        [Test]
        public void should_exchange_the_code_with_the_verifier()
        {
            var result = JObject.Parse(Subject.RequestAction("getOAuthToken", new Dictionary<string, string>
            {
                { "code", "abc" },
                { "codeVerifier", "verifier" },
                { "redirectUri", "http://kawarr/oauth.html" }
            }).ToJson());

            Content(0).Should().Be("client_id=client-123&grant_type=authorization_code&code=abc&redirect_uri=http%3A%2F%2Fkawarr%2Foauth.html&code_verifier=verifier");
            result.Value<string>("accessToken").Should().Be("new-tok");
            result.Value<string>("refreshToken").Should().Be("new-refresh");
        }
    }
}
