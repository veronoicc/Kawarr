using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Common.Http;
using NzbDrone.Core.ImportLists;
using NzbDrone.Core.ImportLists.AniList.List;
using NzbDrone.Core.MetadataSource.Mappings;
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
    }
}
