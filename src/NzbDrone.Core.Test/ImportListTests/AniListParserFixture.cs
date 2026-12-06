using System.Collections.Generic;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Common.Http;
using NzbDrone.Core.ImportLists;
using NzbDrone.Core.ImportLists.AniList.List;
using NzbDrone.Core.MetadataSource.Mappings;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.ImportListTests
{
    [TestFixture]
    public class AniListParserFixture : CoreTest
    {
        [Test]
        public void should_map_to_anidb_via_mappings()
        {
            Mocker.GetMock<IAnimeMappingService>()
                  .Setup(m => m.FindByAniListId(16498))
                  .Returns(new AnimeIdMapping { AniDbId = 9541, AniListId = 16498, MalId = 16498 });

            var request = new ImportListRequest("https://graphql.anilist.co", HttpAccept.Json);
            var response = new ImportListResponse(request, new HttpResponse(request.HttpRequest, new HttpHeader(), ReadAllText("Files/ImportLists/anilist-list.json")));
            var parser = new AniListParser(new AniListSettings { ImportFinished = true }, Mocker.Resolve<IAnimeMappingService>());

            var items = parser.ParseResponse(response);

            items.Should().HaveCount(2);
            items[0].AniListId.Should().Be(16498);
            items[0].AniDbId.Should().Be(9541);
            items[0].MalId.Should().Be(16498);
            items[1].AniListId.Should().Be(99999999);
            items[1].AniDbId.Should().Be(0);
        }

        [Test]
        public void should_map_progress_and_entry_status()
        {
            var items = Parse("anilist-list.json", new AniListSettings { ImportFinished = true });

            items[0].WatchedEpisodes.Should().Be(3);
            items[0].EntryStatus.Should().Be(ImportListEntryStatus.Active);
        }

        [Test]
        public void should_keep_tracked_completed_entries_regardless_of_media_status()
        {
            var items = Parse("anilist-list-tracked.json", new AniListSettings { ImportFinished = false }, trackCompleted: true);

            items.Should().ContainSingle();
            items[0].AniListId.Should().Be(1);
            items[0].EntryStatus.Should().Be(ImportListEntryStatus.Completed);
            items[0].WatchedEpisodes.Should().Be(12);
        }

        private IList<ImportListItemInfo> Parse(string file, AniListSettings settings, bool trackCompleted = false)
        {
            var request = new ImportListRequest("https://graphql.anilist.co", HttpAccept.Json);
            var response = new ImportListResponse(request, new HttpResponse(request.HttpRequest, new HttpHeader(), ReadAllText($"Files/ImportLists/{file}")));
            var parser = new AniListParser(settings, Mocker.Resolve<IAnimeMappingService>()) { TrackCompleted = trackCompleted };

            return parser.ParseResponse(response);
        }
    }
}
