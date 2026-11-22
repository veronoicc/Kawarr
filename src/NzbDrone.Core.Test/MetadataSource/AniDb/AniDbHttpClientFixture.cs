using System;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Http;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.Exceptions;
using NzbDrone.Core.MetadataSource.AniDb;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.MetadataSource.AniDb
{
    [TestFixture]
    public class AniDbHttpClientFixture : CoreTest<AniDbHttpClient>
    {
        private const string AnimeXml = "<?xml version=\"1.0\" encoding=\"UTF-8\"?><anime id=\"7525\" restricted=\"false\"><type>TV Series</type></anime>";

        private AniDbCache _stored;
        private int _executeCount;
        private HttpRequest _lastRequest;
        private string _responseBody;

        [SetUp]
        public void Setup()
        {
            _stored = null;
            _executeCount = 0;
            _lastRequest = null;
            _responseBody = AnimeXml;

            Mocker.GetMock<IAniDbCacheRepository>()
                  .Setup(r => r.FindByAniDbId(It.IsAny<int>()))
                  .Returns(() => _stored);

            Mocker.GetMock<IAniDbCacheRepository>()
                  .Setup(r => r.UpsertByAniDbId(It.IsAny<AniDbCache>()))
                  .Callback<AniDbCache>(c => _stored = c);

            Mocker.GetMock<IHttpClient>()
                  .Setup(c => c.Execute(It.IsAny<HttpRequest>()))
                  .Returns<HttpRequest>(r =>
                  {
                      Interlocked.Increment(ref _executeCount);
                      _lastRequest = r;
                      Thread.Sleep(20);
                      return new HttpResponse(r, new HttpHeader(), _responseBody);
                  });
        }

        [Test]
        public void should_fetch_and_cache_xml()
        {
            Subject.GetAnimeXml(7525).Should().Be(AnimeXml);

            _executeCount.Should().Be(1);
            _stored.AniDbId.Should().Be(7525);
            _stored.GetXml().Should().Be(AnimeXml);
            _stored.FetchedAt.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromSeconds(5));
        }

        [Test]
        public void should_return_cached_xml_when_younger_than_24h()
        {
            _stored = AniDbCache.Create(7525, AnimeXml, DateTime.UtcNow.AddHours(-23));

            Subject.GetAnimeXml(7525).Should().Be(AnimeXml);

            _executeCount.Should().Be(0);
        }

        [Test]
        public void should_refetch_when_cache_older_than_24h()
        {
            _stored = AniDbCache.Create(7525, "<anime id=\"7525\" restricted=\"false\" />", DateTime.UtcNow.AddHours(-25));

            Subject.GetAnimeXml(7525).Should().Be(AnimeXml);

            _executeCount.Should().Be(1);
        }

        [Test]
        public void should_not_request_same_aid_twice_within_24h_even_when_called_concurrently()
        {
            var subject = Subject;

            Parallel.For(0, 10, new ParallelOptions { MaxDegreeOfParallelism = 10 }, _ => subject.GetAnimeXml(7525).Should().Be(AnimeXml));

            _executeCount.Should().Be(1);
        }

        [Test]
        public void should_use_rate_limit_key_and_interval()
        {
            Subject.GetAnimeXml(7525);

            _lastRequest.RateLimit.Should().Be(TimeSpan.FromMilliseconds(2500));
            _lastRequest.RateLimitKey.Should().Be("anidb-http");
        }

        [Test]
        public void should_build_request_url_and_user_agent()
        {
            Subject.GetAnimeXml(7525);

            _lastRequest.Url.FullUri.Should().Be("http://api.anidb.net:9001/httpapi?request=anime&client=kawarrhttp&clientver=1&protover=1&aid=7525");
            _lastRequest.Headers["User-Agent"].Should().StartWith("Kawarr/");
        }

        [Test]
        public void should_set_ban_and_throw_on_banned_error()
        {
            _responseBody = "<error>Banned</error>";

            Action act = () => Subject.GetAnimeXml(7525);

            act.Should().Throw<AniDbBannedException>();

            Mocker.GetMock<IConfigService>()
                  .VerifySet(c => c.AniDbBannedUntil = It.Is<DateTime>(d => d > DateTime.UtcNow.AddHours(23) && d < DateTime.UtcNow.AddHours(25)), Times.Once());

            _stored.Should().BeNull();
            ExceptionVerification.ExpectedWarns(1);
        }

        [Test]
        public void should_return_stale_cache_while_banned()
        {
            _stored = AniDbCache.Create(7525, AnimeXml, DateTime.UtcNow.AddDays(-3));
            Mocker.GetMock<IConfigService>().SetupGet(c => c.AniDbBannedUntil).Returns(DateTime.UtcNow.AddHours(5));

            Subject.GetAnimeXml(7525).Should().Be(AnimeXml);

            _executeCount.Should().Be(0);
        }

        [Test]
        public void should_throw_banned_without_request_when_banned_and_not_cached()
        {
            Mocker.GetMock<IConfigService>().SetupGet(c => c.AniDbBannedUntil).Returns(DateTime.UtcNow.AddHours(5));

            Action act = () => Subject.GetAnimeXml(7525);

            act.Should().Throw<AniDbBannedException>();
            _executeCount.Should().Be(0);
        }

        [Test]
        public void should_throw_series_not_found_on_anime_not_found()
        {
            _responseBody = "<error>Anime not found</error>";

            Action act = () => Subject.GetAnimeXml(1);

            act.Should().Throw<SeriesNotFoundException>().Which.TvdbSeriesId.Should().Be(1);
        }

        [Test]
        public void should_not_request_an_unknown_aid_again_within_24h()
        {
            _responseBody = "<error>Anime not found</error>";

            Action act = () => Subject.GetAnimeXml(1);

            act.Should().Throw<SeriesNotFoundException>();
            act.Should().Throw<SeriesNotFoundException>();
            act.Should().Throw<SeriesNotFoundException>();

            _executeCount.Should().Be(1);

            // other aids are unaffected
            _responseBody = AnimeXml;
            Subject.GetAnimeXml(2).Should().Be(AnimeXml);
            _executeCount.Should().Be(2);
        }

        [Test]
        public void should_throw_client_exception_on_invalid_client()
        {
            _responseBody = "<error>Client Values Missing or Invalid</error>";

            Action act = () => Subject.GetAnimeXml(1);

            act.Should().Throw<AniDbClientException>();
            Subject.ClientRejected.Should().BeTrue();
        }

        [Test]
        public void should_throw_generic_exception_on_other_error()
        {
            _responseBody = "<error>Anidb Out Of Service - Trying again later</error>";

            Action act = () => Subject.GetAnimeXml(1);

            act.Should().Throw<AniDbException>().WithMessage("*Out Of Service*");
        }

        [Test]
        public void should_not_cache_unexpected_body()
        {
            _responseBody = "<html>Cloudflare</html>";

            Action act = () => Subject.GetAnimeXml(1);

            act.Should().Throw<AniDbException>();
            _stored.Should().BeNull();
        }
    }
}
