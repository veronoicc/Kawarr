using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Serializer;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.Exceptions;
using NzbDrone.Core.Franchises;
using NzbDrone.Core.MediaCover;
using NzbDrone.Core.MetadataSource;
using NzbDrone.Core.MetadataSource.AniDb;
using NzbDrone.Core.MetadataSource.AniList;
using NzbDrone.Core.MetadataSource.Mappings;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Core.Tv;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.MetadataSource
{
    [TestFixture]
    public class AnimeMetadataProviderFixture : CoreTest<AnimeMetadataProvider>
    {
        private AnimeIdMapping _oreimoMapping;
        private AniListMedia _oreimoAniList;

        [SetUp]
        public void Setup()
        {
            _oreimoMapping = new AnimeIdMapping { AniDbId = 7525, AniListId = 8769, MalId = 8769, TvdbId = 133391 };

            var media = JsonNode.Parse(ReadAllText("Files/AniList/media-8769.json"))["data"]["Media"].ToJsonString();
            _oreimoAniList = Json.Deserialize<AniListMedia>(media);

            Mocker.GetMock<IConfigService>().SetupGet(c => c.TitleLanguage).Returns(TitleLanguage.Romaji);

            Mocker.GetMock<IAniDbHttpClient>()
                  .Setup(c => c.GetAnimeXml(7525))
                  .Returns(() => ReadAllText("Files/AniDb/7525.xml"));

            Mocker.GetMock<IAnimeMappingService>().Setup(m => m.FindByAniDbId(7525)).Returns(_oreimoMapping);
            Mocker.GetMock<IAnimeMappingService>().Setup(m => m.FindByAniListId(8769)).Returns(_oreimoMapping);

            Mocker.GetMock<IAniListClient>().Setup(a => a.GetMedia(8769)).Returns(_oreimoAniList);
            Mocker.GetMock<IAniListClient>()
                  .Setup(a => a.GetMediaBatch(It.IsAny<IEnumerable<int>>()))
                  .Returns(new List<AniListMedia> { _oreimoAniList });

            Mocker.GetMock<IAniDbTitlesService>()
                  .Setup(t => t.GetTitles(7525))
                  .Returns(OreimoTitles());
        }

        private static List<AniDbTitle> OreimoTitles()
        {
            return new List<AniDbTitle>
            {
                new AniDbTitle { AniDbId = 7525, Title = "Ore no Imouto ga Konna ni Kawaii Wake ga Nai", Language = "x-jat", Type = "main" },
                new AniDbTitle { AniDbId = 7525, Title = "Oreimo", Language = "en", Type = "official" },
                new AniDbTitle { AniDbId = 7525, Title = "俺の妹がこんなに可愛いわけがない", Language = "ja", Type = "official" },
                new AniDbTitle { AniDbId = 7525, Title = "oreimo", Language = "x-jat", Type = "short" }
            };
        }

        [Test]
        public void should_get_series_info_and_persist_relations()
        {
            var (series, episodes) = Subject.GetSeriesInfo(7525);

            series.AniDbId.Should().Be(7525);
            series.TvdbId.Should().Be(133391);
            episodes.Should().NotBeEmpty();

            Mocker.GetMock<IAnimeRelationRepository>()
                  .Verify(r => r.ReplaceFor(7525, It.Is<List<AnimeRelation>>(l => l.Count == 3)), Times.Once());
        }

        [Test]
        public void should_still_map_when_anilist_fails()
        {
            Mocker.GetMock<IAniListClient>().Setup(a => a.GetMedia(It.IsAny<int>())).Throws(new AniListException("down"));

            var (series, _) = Subject.GetSeriesInfo(7525);

            series.AniDbId.Should().Be(7525);
            series.Images.Should().ContainSingle(i => i.CoverType == MediaCoverTypes.Poster);

            ExceptionVerification.ExpectedWarns(1);
        }

        [Test]
        public void should_propagate_series_not_found()
        {
            Mocker.GetMock<IAniDbHttpClient>().Setup(c => c.GetAnimeXml(1)).Throws(new SeriesNotFoundException(1));

            Assert.Throws<SeriesNotFoundException>(() => Subject.GetSeriesInfo(1));
        }

        [Test]
        public void should_resolve_anidb_prefix()
        {
            var result = Subject.SearchForNewSeries("anidb:7525");

            result.Should().ContainSingle();
            result[0].AniDbId.Should().Be(7525);
            result[0].Title.Should().Be("Ore no Imouto ga Konna ni Kawaii Wake ga Nai");
            result[0].TitleEnglish.Should().Be("Oreimo");
            result[0].TvdbId.Should().Be(133391);
            result[0].Images.Should().Contain(i => i.CoverType == MediaCoverTypes.Poster);

            // lightweight result: no full AniDB fetch
            Mocker.GetMock<IAniDbHttpClient>().Verify(c => c.GetAnimeXml(It.IsAny<int>()), Times.Never());
        }

        [Test]
        public void should_resolve_anilist_prefix_via_mapping()
        {
            var result = Subject.SearchForNewSeriesByAniListId(8769);

            result.Should().ContainSingle(s => s.AniDbId == 7525);

            Mocker.GetMock<IAnimeMappingService>().Verify(m => m.FindByAniListId(8769), Times.Once());
        }

        [Test]
        public void should_resolve_mal_and_tvdb_and_imdb_prefixes_via_mapping()
        {
            Mocker.GetMock<IAnimeMappingService>().Setup(m => m.FindByMalId(8769)).Returns(_oreimoMapping);
            Mocker.GetMock<IAnimeMappingService>().Setup(m => m.FindByTvdbId(133391)).Returns(new List<AnimeIdMapping> { _oreimoMapping });
            Mocker.GetMock<IAnimeMappingService>().Setup(m => m.FindByImdbId("tt1712127")).Returns(_oreimoMapping);
            Mocker.GetMock<IAnimeMappingService>().Setup(m => m.FindByTmdbTvId(1)).Returns(new List<AnimeIdMapping> { _oreimoMapping });

            Subject.SearchForNewSeries("mal:8769").Should().ContainSingle(s => s.AniDbId == 7525);
            Subject.SearchForNewSeries("tvdb:133391").Should().ContainSingle(s => s.AniDbId == 7525);
            Subject.SearchForNewSeries("imdb:tt1712127").Should().ContainSingle(s => s.AniDbId == 7525);
            Subject.SearchForNewSeries("tmdb:1").Should().ContainSingle(s => s.AniDbId == 7525);
            Subject.SearchForNewSeriesByMyAnimeListId(8769).Should().ContainSingle(s => s.AniDbId == 7525);
            Subject.SearchForNewSeriesByTmdbId(1).Should().ContainSingle(s => s.AniDbId == 7525);
            Subject.SearchForNewSeriesByImdbId("tt1712127").Should().ContainSingle(s => s.AniDbId == 7525);
        }

        [Test]
        public void should_return_empty_for_unknown_prefix_value()
        {
            Subject.SearchForNewSeries("anilist:abc").Should().BeEmpty();
            Subject.SearchForNewSeries("anilist:999").Should().BeEmpty();
        }

        [Test]
        public void should_return_library_series_instead_of_search_result()
        {
            var existing = new Series { Id = 3, AniDbId = 7525, Title = "Library" };
            Mocker.GetMock<ISeriesService>().Setup(s => s.FindByAniDbId(7525)).Returns(existing);

            Subject.SearchForNewSeriesByAniDbId(7525).Should().ContainSingle().Which.Should().BeSameAs(existing);
        }

        [Test]
        public void should_rank_titles_search()
        {
            Mocker.GetMock<IAniDbTitlesService>()
                  .Setup(t => t.Search("oreimo", 25))
                  .Returns(new List<AniDbTitle>
                  {
                      new AniDbTitle { AniDbId = 9134, Title = "Oreimo", Language = "en", Type = "official" },
                      new AniDbTitle { AniDbId = 7525, Title = "Oreimo", Language = "en", Type = "official" }
                  });

            var other = new AnimeIdMapping { AniDbId = 9134, AniListId = 12 };
            Mocker.GetMock<IAnimeMappingService>().Setup(m => m.FindByAniDbId(9134)).Returns(other);
            Mocker.GetMock<IAniDbTitlesService>()
                  .Setup(t => t.GetTitles(9134))
                  .Returns(new List<AniDbTitle> { new AniDbTitle { AniDbId = 9134, Title = "Ore no Imouto ga Konna ni Kawaii Wake ga Nai.", Language = "x-jat", Type = "main" } });

            var result = Subject.SearchForNewSeries("oreimo");

            result.Select(s => s.AniDbId).Should().Equal(9134, 7525);

            // one batched AniList query for the whole result page
            Mocker.GetMock<IAniListClient>().Verify(a => a.GetMediaBatch(It.Is<IEnumerable<int>>(ids => ids.OrderBy(i => i).SequenceEqual(new[] { 12, 8769 }))), Times.Once());
        }

        [Test]
        public void should_reject_path_like_search_terms()
        {
            Assert.Throws<InvalidSearchTermException>(() => Subject.SearchForNewSeries(@"C:\Anime\Oreimo"));
        }

        [Test]
        public void should_still_return_results_when_anilist_batch_fails()
        {
            Mocker.GetMock<IAniListClient>().Setup(a => a.GetMediaBatch(It.IsAny<IEnumerable<int>>())).Throws(new AniListException("down"));

            var result = Subject.SearchForNewSeriesByAniDbId(7525);

            result.Should().ContainSingle();
            result[0].Images.Should().BeEmpty();

            ExceptionVerification.ExpectedWarns(1);
        }
    }
}
