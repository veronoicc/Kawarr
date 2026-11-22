using System;
using System.Net;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Http;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.MetadataSource.Tmdb;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.MetadataSource.Tmdb
{
    [TestFixture]
    public class TmdbClientFixture : CoreTest<TmdbClient>
    {
        private HttpRequest _request;

        private void GivenKey(string key, string body = "{\"name\":\"East Blue\"}", HttpStatusCode status = HttpStatusCode.OK)
        {
            Mocker.GetMock<IConfigService>().SetupGet(c => c.TmdbApiKey).Returns(key);
            Mocker.GetMock<IHttpClient>()
                  .Setup(h => h.Execute(It.IsAny<HttpRequest>()))
                  .Returns<HttpRequest>(r =>
                  {
                      _request = r;
                      return new HttpResponse(r, new HttpHeader(), body, status);
                  });
        }

        [Test]
        public void should_throw_when_not_configured()
        {
            GivenKey(string.Empty);

            Action action = () => Subject.GetSeason(1, 1);

            action.Should().Throw<TmdbNotConfiguredException>();
            Mocker.GetMock<IHttpClient>().Verify(h => h.Execute(It.IsAny<HttpRequest>()), Times.Never());
        }

        [Test]
        public void should_send_short_key_as_api_key_with_rate_limit()
        {
            GivenKey("0123456789abcdef0123456789abcdef");

            Subject.GetSeason(5, 2).Name.Should().Be("East Blue");

            _request.Url.FullUri.Should().Be("https://api.themoviedb.org/3/tv/5/season/2?api_key=0123456789abcdef0123456789abcdef");
            _request.RateLimit.Should().Be(TimeSpan.FromMilliseconds(250));
            _request.RateLimitKey.Should().Be("tmdb");
            _request.Headers.ContainsKey("Authorization").Should().BeFalse();
        }

        [Test]
        public void should_send_long_key_as_bearer_token()
        {
            var token = new string('a', 60);
            GivenKey(token, "{\"results\":[{\"id\":\"abc\",\"name\":\"Arcs\",\"type\":5,\"episode_count\":10,\"group_count\":2}]}");

            var groups = Subject.GetEpisodeGroups(5);

            groups.Should().ContainSingle().Which.Id.Should().Be("abc");
            _request.Url.FullUri.Should().Be("https://api.themoviedb.org/3/tv/5/episode_groups");
            _request.Headers["Authorization"].Should().Be($"Bearer {token}");
        }

        [Test]
        public void should_throw_tmdb_exception_on_http_error()
        {
            GivenKey("0123456789abcdef0123456789abcdef", "{}", HttpStatusCode.NotFound);

            Action action = () => Subject.GetEpisodeGroup("abc");

            action.Should().Throw<TmdbException>();
        }

        [Test]
        public void should_send_40_char_key_as_api_key()
        {
            GivenKey(new string('a', 40));

            Subject.GetSeason(5, 2);

            _request.Url.FullUri.Should().Contain("api_key=");
            _request.Headers.ContainsKey("Authorization").Should().BeFalse();
        }

        [Test]
        public void should_send_41_char_key_as_bearer_token()
        {
            GivenKey(new string('a', 41));

            Subject.GetSeason(5, 2);

            _request.Url.FullUri.Should().NotContain("api_key");
            _request.Headers["Authorization"].Should().StartWith("Bearer ");
        }

        [Test]
        public void should_wrap_transport_errors_without_leaking_the_key()
        {
            GivenKey("0123456789abcdef0123456789abcdef");
            Mocker.GetMock<IHttpClient>()
                  .Setup(h => h.Execute(It.IsAny<HttpRequest>()))
                  .Throws(new WebException("failed https://api.themoviedb.org/3/tv/5?api_key=0123456789abcdef0123456789abcdef"));

            Action action = () => Subject.GetSeason(5, 2);

            action.Should().Throw<TmdbException>().Which.Message.Should().NotContain("0123456789abcdef");
        }

        [Test]
        public void should_wrap_http_request_exceptions()
        {
            GivenKey("0123456789abcdef0123456789abcdef");
            Mocker.GetMock<IHttpClient>()
                  .Setup(h => h.Execute(It.IsAny<HttpRequest>()))
                  .Throws(new System.Net.Http.HttpRequestException("failed"));

            Action action = () => Subject.GetSeason(5, 2);

            action.Should().Throw<TmdbException>();
        }
    }
}
