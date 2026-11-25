using System;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Http;
using NzbDrone.Core.Indexers;
using NzbDrone.Core.Indexers.BakaBT;
using NzbDrone.Core.IndexerSearch.Definitions;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.IndexerTests.BakaBTTests
{
    [TestFixture]
    public class BakaBTFixture : CoreTest<BakaBT>
    {
        [SetUp]
        public void Setup()
        {
            Subject.Definition = new IndexerDefinition
            {
                Name = "BakaBT",
                Settings = new BakaBTSettings { Username = "user", Password = "pass" }
            };
        }

        [Test]
        public async Task should_parse_recent_feed()
        {
            var feed = ReadAllText(@"Files/Indexers/BakaBT/browse.html");

            Mocker.GetMock<IHttpClient>()
                .Setup(o => o.ExecuteAsync(It.Is<HttpRequest>(v => v.Method == HttpMethod.Get)))
                .ReturnsAsync((HttpRequest r, CancellationToken _) => new HttpResponse(r, new HttpHeader { { "Content-Type", "text/html" } }, feed));

            var releases = await Subject.FetchRecent();

            releases.Should().HaveCount(2);

            var first = releases.First().Should().BeOfType<TorrentInfo>().Subject;

            first.Title.Should().Be("Attack on Titan (2013) [BD 1080p] [Dual Audio]");
            first.DownloadProtocol.Should().Be(DownloadProtocol.Torrent);
            first.InfoUrl.Should().Be("https://bakabt.me/torrent/12345/shingeki-no-kyojin");
            first.DownloadUrl.Should().Be("https://bakabt.me/download.php?id=12345");
            first.Size.Should().BeInRange(13_421_772_700, 13_421_772_900);
            first.Seeders.Should().Be(35);
            first.Peers.Should().Be(37);
            first.PublishDate.Should().Be(new DateTime(2015, 7, 22, 0, 0, 0, DateTimeKind.Utc));
            first.Indexer.Should().Be("BakaBT");

            var second = releases.Last();

            second.Title.Should().Be("Attack on Titan OVA [720p]");
        }

        [Test]
        public async Task should_login_and_retry_when_login_form_returned()
        {
            var feed = ReadAllText(@"Files/Indexers/BakaBT/browse.html");
            var loggedIn = false;

            Mocker.GetMock<IHttpClient>()
                .Setup(o => o.ExecuteAsync(It.IsAny<HttpRequest>()))
                .ReturnsAsync((HttpRequest r, CancellationToken _) =>
                {
                    if (r.Method == HttpMethod.Post)
                    {
                        loggedIn = true;
                        return new HttpResponse(r, new HttpHeader(), "<html>welcome</html>");
                    }

                    if (r.Url.FullUri.EndsWith("login.php"))
                    {
                        return new HttpResponse(r, new HttpHeader(), "<form id=\"loginForm\"><input type=\"hidden\" name=\"loginKey\" value=\"abc123\"></form>");
                    }

                    return new HttpResponse(r, new HttpHeader(), loggedIn ? feed : "<form id=\"loginForm\"></form>");
                });

            var releases = await Subject.FetchRecent();

            releases.Should().HaveCount(2);

            Mocker.GetMock<IHttpClient>().Verify(
                o => o.ExecuteAsync(It.Is<HttpRequest>(r => r.Method == HttpMethod.Post && r.StoreResponseCookie)),
                Times.Once());
        }

        [Test]
        public async Task should_record_failure_when_login_does_not_succeed()
        {
            Mocker.GetMock<IHttpClient>()
                .Setup(o => o.ExecuteAsync(It.IsAny<HttpRequest>()))
                .ReturnsAsync((HttpRequest r, CancellationToken _) => new HttpResponse(r, new HttpHeader(), "<form id=\"loginForm\"></form>"));

            var releases = await Subject.FetchRecent();

            releases.Should().BeEmpty();
            ExceptionVerification.ExpectedWarns(1);

            Mocker.GetMock<IIndexerStatusService>().Verify(o => o.RecordFailure(It.IsAny<int>(), It.IsAny<TimeSpan>()), Times.Once());
        }

        [Test]
        public async Task should_skip_non_anime_rows_including_following_alt_rows_and_rate_limit_requests()
        {
            var feed = ReadAllText(@"Files/Indexers/BakaBT/browse.html");
            HttpRequest captured = null;

            Mocker.GetMock<IHttpClient>()
                .Setup(o => o.ExecuteAsync(It.IsAny<HttpRequest>()))
                .ReturnsAsync((HttpRequest r, CancellationToken _) =>
                {
                    captured = r;
                    return new HttpResponse(r, new HttpHeader(), feed);
                });

            var releases = await Subject.FetchRecent();

            releases.Select(r => r.Title).Should().NotContain(t => t.Contains("Manga"));
            releases.Should().HaveCount(2);
            captured.RateLimit.Should().BeGreaterThan(TimeSpan.Zero);
            captured.RateLimitKey.Should().NotBeNull();
        }

        [Test]
        public void should_search_by_title_with_adult_flag()
        {
            var generator = new BakaBTRequestGenerator { Settings = new BakaBTSettings { AdultContent = true } };

            generator.GetSearchRequests(new AnimeEpisodeSearchCriteria { SceneTitles = new() { "Kanata kara" }, AbsoluteEpisodeNumber = 8 })
                .GetAllTiers().SelectMany(t => t).Single().Url.FullUri
                .Should().Be("https://bakabt.me/browse.php?only=0&hentai=1&incomplete=1&lossless=1&hd=1&multiaudio=1&bonus=1&reorder=1&q=Kanata+kara");

            generator.GetSearchRequests(new AnimeSeasonSearchCriteria { SceneTitles = new() { "Kanata kara" }, SeasonNumber = 1 })
                .GetAllTiers().SelectMany(t => t).Single().Url.FullUri
                .Should().EndWith("&q=Kanata+kara");
        }
    }
}
