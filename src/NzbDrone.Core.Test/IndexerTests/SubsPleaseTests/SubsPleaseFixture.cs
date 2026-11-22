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
using NzbDrone.Core.Indexers.SubsPlease;
using NzbDrone.Core.IndexerSearch.Definitions;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.IndexerTests.SubsPleaseTests
{
    [TestFixture]
    public class SubsPleaseFixture : CoreTest<SubsPlease>
    {
        [SetUp]
        public void Setup()
        {
            Subject.Definition = new IndexerDefinition
            {
                Name = "SubsPlease",
                Settings = new SubsPleaseSettings()
            };
        }

        [Test]
        public async Task should_parse_recent_feed()
        {
            var feed = ReadAllText(@"Files/Indexers/SubsPlease/latest.json");

            HttpRequest captured = null;

            Mocker.GetMock<IHttpClient>()
                .Setup(o => o.ExecuteAsync(It.Is<HttpRequest>(v => v.Method == HttpMethod.Get)))
                .ReturnsAsync((HttpRequest r, CancellationToken _) =>
                {
                    captured = r;
                    return new HttpResponse(r, new HttpHeader { { "Content-Type", "application/json" } }, feed);
                });

            var releases = await Subject.FetchRecent();

            captured.Url.FullUri.Should().Be("https://subsplease.org/api/?f=latest&tz=UTC");

            releases.Should().HaveCount(9);

            var first = releases.First().Should().BeOfType<TorrentInfo>().Subject;

            first.Title.Should().Be("[SubsPlease] Dark Summoner to Dekiteiru - 08 (480p)");
            first.DownloadProtocol.Should().Be(DownloadProtocol.Torrent);
            first.Size.Should().Be(89460543);
            first.MagnetUrl.Should().StartWith("magnet:?xt=urn:btih:UEZ3VGD76O4NV73YM5BS57P7LBQGGZFJ");
            first.DownloadUrl.Should().Be(first.MagnetUrl);
            first.InfoUrl.Should().Be("https://subsplease.org/shows/dark-summoner-to-dekiteiru/");
            first.PublishDate.Should().Be(new DateTime(2026, 11, 22, 15, 23, 0, DateTimeKind.Utc));
            first.Seeders.Should().Be(1);
            first.Peers.Should().Be(2);
            first.InfoHash.Should().NotBeNullOrEmpty();
            first.Indexer.Should().Be("SubsPlease");

            releases.Select(r => r.Title).Should().Contain("[SubsPlease] Dragon Ball Super - Beerus - 07 (1080p)");
        }

        [Test]
        public void should_return_no_releases_for_empty_array_response()
        {
            var parser = new SubsPleaseParser(new SubsPleaseSettings());
            var request = new HttpRequest("https://subsplease.org/api/");
            var response = new IndexerResponse(new IndexerRequest(request), new HttpResponse(request, new HttpHeader(), "[]"));

            parser.ParseResponse(response).Should().BeEmpty();
        }

        [Test]
        public void should_search_title_with_episode_text()
        {
            var generator = new SubsPleaseRequestGenerator { Settings = new SubsPleaseSettings() };

            var requests = generator.GetSearchRequests(new AnimeEpisodeSearchCriteria
            {
                SceneTitles = new() { "Dark Summoner to Dekiteiru" },
                AbsoluteEpisodeNumber = 8
            }).GetAllTiers().SelectMany(t => t).ToList();

            requests.Should().ContainSingle();
            requests[0].Url.FullUri.Should().Be("https://subsplease.org/api/?f=search&tz=UTC&s=Dark+Summoner+to+Dekiteiru+08");
        }

        [Test]
        public void should_search_title_only_for_season_and_without_number_for_specials()
        {
            var generator = new SubsPleaseRequestGenerator { Settings = new SubsPleaseSettings() };

            generator.GetSearchRequests(new AnimeSeasonSearchCriteria { SceneTitles = new() { "Kanata kara" }, SeasonNumber = 1 })
                .GetAllTiers().SelectMany(t => t).Single().Url.FullUri
                .Should().EndWith("s=Kanata+kara");

            generator.GetSearchRequests(new AnimeEpisodeSearchCriteria { SceneTitles = new() { "Kanata kara" } })
                .GetAllTiers().SelectMany(t => t).Single().Url.FullUri
                .Should().EndWith("s=Kanata+kara");
        }
    }
}
