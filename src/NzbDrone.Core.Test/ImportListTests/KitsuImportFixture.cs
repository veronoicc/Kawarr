using System.Collections.Generic;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Http;
using NzbDrone.Core.ImportLists;
using NzbDrone.Core.ImportLists.Kitsu;
using NzbDrone.Core.MetadataSource.Mappings;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.ImportListTests
{
    [TestFixture]
    public class KitsuImportFixture : CoreTest<KitsuImport>
    {
        private readonly List<HttpRequest> _requests = new();

        [SetUp]
        public void Setup()
        {
            _requests.Clear();

            Subject.Definition = new ImportListDefinition
            {
                Id = 1,
                Name = "Kitsu",
                Settings = new KitsuSettings { Username = "veronoi", ListStatuses = new[] { (int)KitsuStatus.Current, (int)KitsuStatus.Planned } }
            };

            Mocker.GetMock<IHttpClient>()
                  .Setup(c => c.Get(It.IsAny<HttpRequest>()))
                  .Returns<HttpRequest>(r =>
                  {
                      _requests.Add(r);

                      var body = r.Url.Path.EndsWith("/users")
                          ? ReadAllText("Files/ImportLists/kitsu-users.json")
                          : ReadAllText("Files/ImportLists/kitsu-library-entries.json");

                      return new HttpResponse(r, new HttpHeader(), body);
                  });
        }

        [Test]
        public void should_resolve_user_and_map_anidb_from_mappings()
        {
            Mocker.GetMock<IAnimeMappingService>()
                  .Setup(m => m.FindByKitsuId(12))
                  .Returns(new AnimeIdMapping { AniDbId = 4242, MalId = 7, AniListId = 8 });

            var items = Subject.GetListItems();

            System.Uri.UnescapeDataString(_requests[0].Url.ToString()).Should().Contain("filter[slug]=veronoi");
            System.Uri.UnescapeDataString(_requests[1].Url.ToString()).Should().Contain("filter[user_id]=55555");
            System.Uri.UnescapeDataString(_requests[1].Url.ToString()).Should().Contain("filter[status]=current,planned");
            System.Uri.UnescapeDataString(_requests[1].Url.ToString()).Should().Contain("include=anime.mappings");

            items.Should().HaveCount(2);
            items[0].Title.Should().Be("Shingeki no Kyojin");
            items[0].AniDbId.Should().Be(9541);
            items[1].AniDbId.Should().Be(4242);
            items[1].MalId.Should().Be(7);
        }

        [Test]
        public void should_pace_every_request_on_the_kitsu_key()
        {
            Subject.GetListItems();

            _requests.Should().NotBeEmpty();
            _requests.Should().OnlyContain(r => r.RateLimit == System.TimeSpan.FromSeconds(1) && r.RateLimitKey == "kitsu");
        }

        [Test]
        public void should_join_selected_statuses_into_the_filter()
        {
            ((KitsuSettings)Subject.Definition.Settings).ListStatuses = new[] { (int)KitsuStatus.Completed, (int)KitsuStatus.OnHold, (int)KitsuStatus.Dropped };

            Subject.GetListItems();

            System.Uri.UnescapeDataString(_requests[1].Url.ToString()).Should().Contain("filter[status]=completed,on_hold,dropped");
        }

        [Test]
        public void should_leave_anidb_id_unset_when_no_mapping_exists()
        {
            var items = Subject.GetListItems();

            items[1].AniDbId.Should().Be(0);
        }

        [Test]
        public void should_map_progress_and_status()
        {
            var items = Subject.GetListItems();

            items[0].WatchedEpisodes.Should().Be(5);
            items[0].EntryStatus.Should().Be(ImportListEntryStatus.Active);
        }

        [Test]
        public void should_add_completed_to_filter_when_tracking()
        {
            ((ImportListDefinition)Subject.Definition).WatchedHandling = WatchedHandlingType.Unmonitor;

            Subject.GetListItems();

            System.Uri.UnescapeDataString(_requests[1].Url.ToString()).Should().Contain("filter[status]=current,planned,completed");
        }

        [Test]
        public void should_not_import_reconsuming_entry_fetched_only_for_tracking()
        {
            ((ImportListDefinition)Subject.Definition).WatchedHandling = WatchedHandlingType.Unmonitor;

            Mocker.GetMock<IHttpClient>()
                  .Setup(c => c.Get(It.IsAny<HttpRequest>()))
                  .Returns<HttpRequest>(r => new HttpResponse(r, new HttpHeader(), r.Url.Path.EndsWith("/users")
                      ? ReadAllText("Files/ImportLists/kitsu-users.json")
                      : "{\"data\":[{\"id\":\"1\",\"type\":\"libraryEntries\",\"attributes\":{\"status\":\"completed\",\"progress\":12,\"reconsuming\":true},\"relationships\":{\"anime\":{\"data\":{\"type\":\"anime\",\"id\":\"7442\"}}}}],\"included\":[],\"links\":{}}"));

            Subject.GetListItems().Should().BeEmpty();
        }
    }
}
