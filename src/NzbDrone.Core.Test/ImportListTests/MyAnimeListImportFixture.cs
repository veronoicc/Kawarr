using System.Collections.Generic;
using System.Linq;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Http;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.ImportLists;
using NzbDrone.Core.ImportLists.MyAnimeList;
using NzbDrone.Core.MetadataSource.Mappings;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.ImportListTests
{
    [TestFixture]
    public class MyAnimeListImportFixture : CoreTest<MyAnimeListImport>
    {
        private const string Body = "{\"data\":[{\"node\":{\"id\":16498,\"title\":\"Shingeki no Kyojin\"},\"list_status\":{\"status\":\"watching\",\"score\":8}}]}";

        [SetUp]
        public void Setup()
        {
            Subject.Definition = new ImportListDefinition
            {
                Id = 1,
                Name = "MAL",
                Settings = new MyAnimeListSettings { Username = "veronoi", ListStatus = (int)MyAnimeListStatus.Watching }
            };

            Mocker.GetMock<IConfigService>().SetupGet(c => c.MalClientId).Returns("client-123");
            Mocker.GetMock<IAnimeMappingService>()
                  .Setup(m => m.FindByMalId(16498))
                  .Returns(new AnimeIdMapping { AniDbId = 9541, AniListId = 16498, MalId = 16498 });
        }

        [Test]
        public void should_send_client_id_header()
        {
            HttpRequest sent = null;

            Mocker.GetMock<IHttpClient>()
                  .Setup(c => c.Execute(It.IsAny<HttpRequest>()))
                  .Returns<HttpRequest>(r =>
                  {
                      sent = r;
                      return new HttpResponse(r, new HttpHeader(), Body);
                  });

            var result = Subject.Fetch();

            sent.Headers["X-MAL-CLIENT-ID"].Should().Be("client-123");
            sent.Headers.ContainsKey("Authorization").Should().BeFalse();
            sent.Url.ToString().Should().StartWith("https://api.myanimelist.net/v2/users/veronoi/animelist");
            sent.Url.ToString().Should().Contain("status=watching");

            result.Series.Single().AniDbId.Should().Be(9541);
        }

        [Test]
        public void should_map_progress_and_rewatching_as_active()
        {
            var body = "{\"data\":[{\"node\":{\"id\":16498,\"title\":\"Shingeki no Kyojin\"},\"list_status\":{\"status\":\"completed\",\"score\":8,\"num_episodes_watched\":25,\"is_rewatching\":true}}]}";

            ((MyAnimeListSettings)Subject.Definition.Settings).ListStatus = (int)MyAnimeListStatus.Completed;
            Mocker.GetMock<IHttpClient>()
                  .Setup(c => c.Execute(It.IsAny<HttpRequest>()))
                  .Returns<HttpRequest>(r => new HttpResponse(r, new HttpHeader(), body));

            var item = Subject.Fetch().Series.Single();

            item.WatchedEpisodes.Should().Be(25);
            item.EntryStatus.Should().Be(ImportListEntryStatus.Active);
        }

        [Test]
        public void should_also_fetch_completed_when_tracking()
        {
            var urls = new List<string>();

            ((ImportListDefinition)Subject.Definition).WatchedHandling = WatchedHandlingType.Unmonitor;

            Mocker.GetMock<IHttpClient>()
                  .Setup(c => c.Execute(It.IsAny<HttpRequest>()))
                  .Returns<HttpRequest>(r =>
                  {
                      urls.Add(r.Url.ToString());
                      return new HttpResponse(r, new HttpHeader(), Body);
                  });

            Subject.Fetch();

            urls.Should().HaveCount(2);
            urls.Should().ContainSingle(u => u.Contains("status=watching"));
            urls.Should().ContainSingle(u => u.Contains("status=completed"));
        }

        [Test]
        public void should_not_import_rewatched_entry_fetched_only_for_tracking()
        {
            var body = "{\"data\":[{\"node\":{\"id\":16498,\"title\":\"Shingeki no Kyojin\"},\"list_status\":{\"status\":\"completed\",\"score\":8,\"num_episodes_watched\":25,\"is_rewatching\":true}}]}";

            ((ImportListDefinition)Subject.Definition).WatchedHandling = WatchedHandlingType.Unmonitor;

            Mocker.GetMock<IHttpClient>()
                  .Setup(c => c.Execute(It.IsAny<HttpRequest>()))
                  .Returns<HttpRequest>(r => new HttpResponse(r, new HttpHeader(), body));

            Subject.Fetch().Series.Should().BeEmpty();
        }

        [Test]
        public void should_not_call_mal_without_a_client_id()
        {
            Mocker.GetMock<IConfigService>().SetupGet(c => c.MalClientId).Returns(string.Empty);

            var result = Subject.Fetch();

            ExceptionVerification.ExpectedWarns(1);

            result.AnyFailure.Should().BeTrue();
            result.Series.Should().BeEmpty();
            Mocker.GetMock<IHttpClient>().Verify(c => c.Execute(It.IsAny<HttpRequest>()), Times.Never());
        }
    }
}
