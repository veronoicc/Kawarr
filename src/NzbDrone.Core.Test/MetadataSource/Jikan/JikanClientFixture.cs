using System.Net;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Http;
using NzbDrone.Core.MetadataSource.Jikan;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.MetadataSource.Jikan
{
    [TestFixture]
    public class JikanClientFixture : CoreTest<JikanClient>
    {
        private HttpRequest _request;

        private void GivenResponse(string body, HttpStatusCode status = HttpStatusCode.OK)
        {
            Mocker.GetMock<IHttpClient>()
                  .Setup(c => c.Execute(It.IsAny<HttpRequest>()))
                  .Returns<HttpRequest>(r =>
                  {
                      _request = r;
                      return new HttpResponse(r, new HttpHeader(), body, status);
                  });
        }

        [Test]
        public void should_use_rate_limit_key_and_interval()
        {
            GivenResponse(ReadAllText("Files/Jikan/episodes-21-page1.json"));

            var page = Subject.GetEpisodes(21, 1);

            page.Data.Should().HaveCount(4);
            _request.RateLimit.TotalMilliseconds.Should().Be(1000);
            _request.RateLimitKey.Should().Be("jikan");
            _request.Url.ToString().Should().Be("https://api.jikan.moe/v4/anime/21/episodes?page=1");
        }

        [Test]
        public void should_throw_when_data_is_null()
        {
            GivenResponse("{\"pagination\":{\"has_next_page\":false},\"data\":null}");

            Subject.Invoking(c => c.GetEpisodes(21, 1)).Should().Throw<JikanException>();
        }

        [Test]
        public void should_throw_on_http_error()
        {
            GivenResponse("{}", HttpStatusCode.TooManyRequests);

            Subject.Invoking(c => c.GetEpisodes(21, 1)).Should().Throw<JikanException>();
        }
    }
}
