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
using NzbDrone.Core.Indexers.Anidex;
using NzbDrone.Core.IndexerSearch.Definitions;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.IndexerTests.AnidexTests
{
    [TestFixture]
    public class AnidexFixture : CoreTest<Anidex>
    {
        [SetUp]
        public void Setup()
        {
            Subject.Definition = new IndexerDefinition
            {
                Name = "Anidex",
                Settings = new AnidexSettings()
            };
        }

        [Test]
        public async Task should_parse_recent_feed()
        {
            var feed = ReadAllText(@"Files/Indexers/Anidex/search.html");

            HttpRequest captured = null;

            Mocker.GetMock<IHttpClient>()
                .Setup(o => o.ExecuteAsync(It.Is<HttpRequest>(v => v.Method == HttpMethod.Get)))
                .ReturnsAsync((HttpRequest r, CancellationToken _) =>
                {
                    captured = r;
                    return new HttpResponse(r, new HttpHeader { { "Content-Type", "text/html" } }, feed);
                });

            var releases = await Subject.FetchRecent();

            captured.Url.FullUri.Should().Be("https://anidex.info/?page=search&s=upload_timestamp&o=desc&group_id=0&id=1,2,3&q=");

            releases.Should().HaveCount(2);

            var first = releases.First().Should().BeOfType<TorrentInfo>().Subject;

            first.Title.Should().Be("[Kawarr-Subs] Attack on Titan - 05 [1080p].mkv");
            first.DownloadProtocol.Should().Be(DownloadProtocol.Torrent);
            first.DownloadUrl.Should().Be("https://anidex.info/dl/aaaa1111");
            first.InfoUrl.Should().Be("https://anidex.info/torrent/aaaa1111");
            first.MagnetUrl.Should().StartWith("magnet:?xt=urn:btih:0123456789abcdef");
            first.MagnetUrl.Should().Contain("&dn=attack-on-titan");
            first.InfoHash.Should().BeEquivalentTo("0123456789abcdef0123456789abcdef01234567");
            first.PublishDate.Should().Be(new DateTime(2026, 11, 22, 10, 30, 0, DateTimeKind.Utc));
            first.Size.Should().BeInRange(1_503_238_550, 1_503_238_560);
            first.Seeders.Should().Be(21);
            first.Peers.Should().Be(24);
            first.Indexer.Should().Be("Anidex");

            var second = releases.Last() as TorrentInfo;

            second.MagnetUrl.Should().BeNull();
            second.Seeders.Should().Be(4);
            second.Peers.Should().Be(4);
        }

        [Test]
        public void should_throw_on_non_ok_status()
        {
            var parser = new AnidexParser(new AnidexSettings());
            var request = new HttpRequest("https://anidex.info/");
            var response = new IndexerResponse(new IndexerRequest(request), new HttpResponse(request, new HttpHeader(), "", System.Net.HttpStatusCode.Forbidden));

            Assert.Throws<NzbDrone.Core.Indexers.Exceptions.IndexerException>(() => parser.ParseResponse(response));
        }

        [Test]
        public void should_build_episode_and_season_queries()
        {
            var generator = new AnidexRequestGenerator { Settings = new AnidexSettings { AuthorisedOnly = true } };

            generator.GetSearchRequests(new AnimeEpisodeSearchCriteria { SceneTitles = new() { "Kanata kara" }, AbsoluteEpisodeNumber = 8 })
                .GetAllTiers().SelectMany(t => t).Single().Url.FullUri
                .Should().Be("https://anidex.info/?page=search&s=upload_timestamp&o=desc&group_id=0&id=1,2,3&a=1&q=Kanata+kara+08");

            generator.GetSearchRequests(new AnimeSeasonSearchCriteria { SceneTitles = new() { "Kanata kara" }, SeasonNumber = 1 })
                .GetAllTiers().SelectMany(t => t).Single().Url.FullUri
                .Should().EndWith("&q=Kanata+kara");
        }
    }
}
