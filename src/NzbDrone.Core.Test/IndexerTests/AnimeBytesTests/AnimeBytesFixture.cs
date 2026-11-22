using System;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Http;
using NzbDrone.Common.Instrumentation;
using NzbDrone.Core.Indexers;
using NzbDrone.Core.Indexers.AnimeBytes;
using NzbDrone.Core.IndexerSearch.Definitions;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.IndexerTests.AnimeBytesTests
{
    [TestFixture]
    public class AnimeBytesFixture : CoreTest<AnimeBytes>
    {
        private const string Passkey = "0123456789abcdef0123456789abcdef";

        private AnimeBytesSettings _settings;

        [SetUp]
        public void Setup()
        {
            _settings = new AnimeBytesSettings
            {
                Username = "someuser",
                Passkey = Passkey,
                AddJapaneseTitle = false,
                AddRomajiTitle = true,
                AddAlternativeTitle = false
            };

            Subject.Definition = new IndexerDefinition { Name = "AnimeBytes", Settings = _settings };
        }

        [Test]
        public async Task should_parse_recent_feed()
        {
            var feed = ReadAllText(@"Files/Indexers/AnimeBytes/search.json");

            Mocker.GetMock<IHttpClient>()
                .Setup(o => o.ExecuteAsync(It.Is<HttpRequest>(v => v.Method == HttpMethod.Get)))
                .ReturnsAsync((HttpRequest r, CancellationToken _) => new HttpResponse(r, new HttpHeader { { "Content-Type", "application/json" } }, feed));

            var releases = await Subject.FetchRecent();

            // TV Special group is skipped; torrent 1001 = filename release + 2 titles, torrent 1002 = 2 titles
            releases.Should().HaveCount(5);

            var newest = releases.First().Should().BeOfType<TorrentInfo>().Subject;

            newest.Title.Should().Be("[Kawarr-Subs] Oreimo - 05 [1080p].mkv");
            newest.DownloadProtocol.Should().Be(DownloadProtocol.Torrent);
            newest.DownloadUrl.Should().Be("https://animebytes.tv/torrent/1001/download/SECRETPASSKEY00000000000000000000");
            newest.InfoUrl.Should().Be("https://animebytes.tv/torrent/1001/group");
            newest.Size.Should().Be(1500000000);
            newest.Seeders.Should().Be(12);
            newest.Peers.Should().Be(13);
            newest.PublishDate.Should().Be(new DateTime(2026, 11, 22, 10, 0, 0, DateTimeKind.Utc));
            newest.Indexer.Should().Be("AnimeBytes");

            var titles = releases.Select(r => r.Title).ToList();

            titles.Should().Contain("[Kawarr-Subs] Oreimo - 05 [Web][MKV][h264][1080p][AAC][Softsubs (Kawarr-Subs)]");
            titles.Should().Contain("[Kawarr-Subs] Ore no Imouto ga Konna ni Kawaii Wake ga Nai - 05 [Web][MKV][h264][1080p][AAC][Softsubs (Kawarr-Subs)]");
            titles.Should().Contain("[Kawarr-Subs] Oreimo [Blu-ray][MKV][h264][1080p][FLAC][Dual Audio][Softsubs (Kawarr-Subs)]");
        }

        [Test]
        public void should_build_search_with_passkey()
        {
            var generator = new AnimeBytesRequestGenerator { Settings = _settings };

            var request = generator.GetSearchRequests(new AnimeEpisodeSearchCriteria { SceneTitles = new() { "Kanata kara" }, AbsoluteEpisodeNumber = 8 })
                .GetAllTiers().SelectMany(t => t).Single();

            var url = request.Url.FullUri;

            url.Should().StartWith("https://animebytes.tv/scrape.php?");
            url.Should().Contain("torrent_pass=" + Passkey);
            url.Should().Contain("username=someuser");
            url.Should().Contain("type=anime");
            url.Should().Contain("searchstr=Kanata+kara");
            url.Should().NotContain("08");

            var cleansed = CleanseLogMessage.Cleanse(url);

            cleansed.Should().NotContain(Passkey);
            cleansed.Should().NotContain("someuser");
        }

        [Test]
        public void should_search_title_only_for_season_and_recent_with_empty_search()
        {
            var generator = new AnimeBytesRequestGenerator { Settings = _settings };

            generator.GetSearchRequests(new AnimeSeasonSearchCriteria { SceneTitles = new() { "Kanata kara" }, SeasonNumber = 1 })
                .GetAllTiers().SelectMany(t => t).Single().Url.FullUri
                .Should().Contain("searchstr=Kanata+kara");

            generator.GetRecentRequests().GetAllTiers().SelectMany(t => t).Single().Url.FullUri
                .Should().Contain("limit=20");
        }

        [Test]
        public void should_throw_on_api_error()
        {
            var parser = new AnimeBytesParser(_settings);
            var request = new HttpRequest("https://animebytes.tv/scrape.php");
            var response = new IndexerResponse(
                new IndexerRequest(request),
                new HttpResponse(request, new HttpHeader { { "Content-Type", "application/json" } }, "{\"error\":\"Invalid passkey\"}"));

            Assert.Throws<NzbDrone.Core.Indexers.Exceptions.IndexerException>(() => parser.ParseResponse(response));
        }
    }
}
