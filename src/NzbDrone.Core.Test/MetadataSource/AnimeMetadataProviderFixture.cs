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
        private AnimeIdMapping _snkMapping;
        private AniListMedia _snkAniList;

        [SetUp]
        public void Setup()
        {
            _snkMapping = new AnimeIdMapping { AniDbId = 9541, AniListId = 16498, MalId = 16498, TvdbId = 133391 };

            var media = JsonNode.Parse(ReadAllText("Files/AniList/media-16498.json"))["data"]["Media"].ToJsonString();
            _snkAniList = Json.Deserialize<AniListMedia>(media);

            Mocker.GetMock<IConfigService>().SetupGet(c => c.TitleLanguage).Returns(TitleLanguage.Romaji);

            Mocker.GetMock<IAniDbHttpClient>()
                  .Setup(c => c.GetAnimeXml(9541))
                  .Returns(() => ReadAllText("Files/AniDb/9541.xml"));

            Mocker.GetMock<IAnimeMappingService>().Setup(m => m.FindByAniDbId(9541)).Returns(_snkMapping);
            Mocker.GetMock<IAnimeMappingService>().Setup(m => m.FindByAniListId(16498)).Returns(_snkMapping);

            Mocker.GetMock<IAniListClient>().Setup(a => a.GetMedia(16498)).Returns(_snkAniList);
            Mocker.GetMock<IAniListClient>()
                  .Setup(a => a.GetMediaBatch(It.IsAny<IEnumerable<int>>()))
                  .Returns(new List<AniListMedia> { _snkAniList });

            Mocker.GetMock<IAniDbTitlesService>()
                  .Setup(t => t.GetTitles(9541))
                  .Returns(SnkTitles());
        }

        private static List<AniDbTitle> SnkTitles()
        {
            return new List<AniDbTitle>
            {
                new AniDbTitle { AniDbId = 9541, Title = "Shingeki no Kyojin", Language = "x-jat", Type = "main" },
                new AniDbTitle { AniDbId = 9541, Title = "Attack on Titan", Language = "en", Type = "official" },
                new AniDbTitle { AniDbId = 9541, Title = "進撃の巨人", Language = "ja", Type = "official" },
                new AniDbTitle { AniDbId = 9541, Title = "snk", Language = "x-jat", Type = "short" }
            };
        }

        [Test]
        public void should_get_series_info_and_persist_relations()
        {
            var (series, episodes) = Subject.GetSeriesInfo(9541);

            series.AniDbId.Should().Be(9541);
            series.TvdbId.Should().Be(133391);
            episodes.Should().NotBeEmpty();

            Mocker.GetMock<IAnimeRelationRepository>()
                  .Verify(r => r.ReplaceFor(9541, It.Is<List<AnimeRelation>>(l => l.Count == 5)), Times.Once());
        }

        [Test]
        public void should_still_map_when_anilist_fails()
        {
            Mocker.GetMock<IAniListClient>().Setup(a => a.GetMedia(It.IsAny<int>())).Throws(new AniListException("down"));

            var (series, _) = Subject.GetSeriesInfo(9541);

            series.AniDbId.Should().Be(9541);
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
            var result = Subject.SearchForNewSeries("anidb:9541");

            result.Should().ContainSingle();
            result[0].AniDbId.Should().Be(9541);
            result[0].Title.Should().Be("Shingeki no Kyojin");
            result[0].TitleEnglish.Should().Be("Attack on Titan");
            result[0].TvdbId.Should().Be(133391);
            result[0].Images.Should().Contain(i => i.CoverType == MediaCoverTypes.Poster);

            // lightweight result: no full AniDB fetch
            Mocker.GetMock<IAniDbHttpClient>().Verify(c => c.GetAnimeXml(It.IsAny<int>()), Times.Never());
        }

        [Test]
        public void should_resolve_anilist_prefix_via_mapping()
        {
            var result = Subject.SearchForNewSeriesByAniListId(16498);

            result.Should().ContainSingle(s => s.AniDbId == 9541);

            Mocker.GetMock<IAnimeMappingService>().Verify(m => m.FindByAniListId(16498), Times.Once());
        }

        [Test]
        public void should_resolve_mal_and_tvdb_and_imdb_prefixes_via_mapping()
        {
            Mocker.GetMock<IAnimeMappingService>().Setup(m => m.FindByMalId(16498)).Returns(_snkMapping);
            Mocker.GetMock<IAnimeMappingService>().Setup(m => m.FindByTvdbId(133391)).Returns(new List<AnimeIdMapping> { _snkMapping });
            Mocker.GetMock<IAnimeMappingService>().Setup(m => m.FindByImdbId("tt1712127")).Returns(_snkMapping);
            Mocker.GetMock<IAnimeMappingService>().Setup(m => m.FindByTmdbTvId(1)).Returns(new List<AnimeIdMapping> { _snkMapping });

            Subject.SearchForNewSeries("mal:16498").Should().ContainSingle(s => s.AniDbId == 9541);
            Subject.SearchForNewSeries("tvdb:133391").Should().ContainSingle(s => s.AniDbId == 9541);
            Subject.SearchForNewSeries("imdb:tt1712127").Should().ContainSingle(s => s.AniDbId == 9541);
            Subject.SearchForNewSeries("tmdb:1").Should().ContainSingle(s => s.AniDbId == 9541);
            Subject.SearchForNewSeriesByMyAnimeListId(16498).Should().ContainSingle(s => s.AniDbId == 9541);
            Subject.SearchForNewSeriesByTmdbId(1).Should().ContainSingle(s => s.AniDbId == 9541);
            Subject.SearchForNewSeriesByImdbId("tt1712127").Should().ContainSingle(s => s.AniDbId == 9541);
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
            var existing = new Series { Id = 3, AniDbId = 9541, Title = "Library" };
            Mocker.GetMock<ISeriesService>().Setup(s => s.FindByAniDbId(9541)).Returns(existing);

            Subject.SearchForNewSeriesByAniDbId(9541).Should().ContainSingle().Which.Should().BeSameAs(existing);
        }

        [Test]
        public void should_rank_titles_search()
        {
            Mocker.GetMock<IAniDbTitlesService>()
                  .Setup(t => t.Search("attack on titan", 25))
                  .Returns(new List<AniDbTitle>
                  {
                      new AniDbTitle { AniDbId = 10944, Title = "Attack on Titan", Language = "en", Type = "official" },
                      new AniDbTitle { AniDbId = 9541, Title = "Attack on Titan", Language = "en", Type = "official" }
                  });

            var other = new AnimeIdMapping { AniDbId = 10944, AniListId = 12 };
            Mocker.GetMock<IAnimeMappingService>().Setup(m => m.FindByAniDbId(10944)).Returns(other);
            Mocker.GetMock<IAniDbTitlesService>()
                  .Setup(t => t.GetTitles(10944))
                  .Returns(new List<AniDbTitle> { new AniDbTitle { AniDbId = 10944, Title = "Shingeki no Kyojin Season 2", Language = "x-jat", Type = "main" } });

            var result = Subject.SearchForNewSeries("attack on titan");

            result.Select(s => s.AniDbId).Should().BeEquivalentTo(new[] { 10944, 9541 });

            // one batched AniList query for the whole result page
            Mocker.GetMock<IAniListClient>().Verify(a => a.GetMediaBatch(It.Is<IEnumerable<int>>(ids => ids.OrderBy(i => i).SequenceEqual(new[] { 12, 16498 }))), Times.Once());
        }

        [Test]
        public void should_order_search_results_exact_then_prefix_then_contains()
        {
            // Returned unordered on purpose: contains, prefix, exact.
            Mocker.GetMock<IAniDbTitlesService>()
                  .Setup(t => t.Search("attack on titan", 25))
                  .Returns(new List<AniDbTitle>
                  {
                      new AniDbTitle { AniDbId = 3, Title = "My Attack on Titan", CleanTitle = "myattackontitan", Language = "en", Type = "official" },
                      new AniDbTitle { AniDbId = 2, Title = "Attack on Titan 2", CleanTitle = "attackontitan2", Language = "en", Type = "official" },
                      new AniDbTitle { AniDbId = 1, Title = "Attack on Titan", CleanTitle = "attackontitan", Language = "en", Type = "official" }
                  });

            foreach (var id in new[] { 1, 2, 3 })
            {
                var aid = id;
                var title = aid == 1 ? "Attack on Titan" : aid == 2 ? "Attack on Titan 2" : "My Attack on Titan";

                Mocker.GetMock<IAniDbTitlesService>()
                      .Setup(t => t.GetTitles(aid))
                      .Returns(new List<AniDbTitle> { new AniDbTitle { AniDbId = aid, Title = title, Language = "x-jat", Type = "main" } });
            }

            Subject.SearchForNewSeries("attack on titan").Select(s => s.AniDbId).Should().Equal(1, 2, 3);
        }

        [TestCase(0)]
        [TestCase(-5)]
        public void should_not_request_anidb_for_invalid_id(int aniDbId)
        {
            Assert.Throws<SeriesNotFoundException>(() => Subject.GetSeriesInfo(aniDbId));

            Mocker.GetMock<IAniDbHttpClient>().Verify(c => c.GetAnimeXml(It.IsAny<int>()), Times.Never());
        }

        [Test]
        public void should_skip_results_when_anidb_is_banned_or_fails()
        {
            Mocker.GetMock<IAniDbTitlesService>()
                  .Setup(t => t.Search("x", 25))
                  .Returns(new List<AniDbTitle>
                  {
                      new AniDbTitle { AniDbId = 11, Title = "X1", CleanTitle = "x1", Language = "en", Type = "official" },
                      new AniDbTitle { AniDbId = 12, Title = "X2", CleanTitle = "x2", Language = "en", Type = "official" },
                      new AniDbTitle { AniDbId = 9541, Title = "X3", CleanTitle = "x3", Language = "en", Type = "official" }
                  });

            // 11 and 12 have no titles in the dump, so they fall back to the full AniDB entry
            Mocker.GetMock<IAniDbHttpClient>().Setup(c => c.GetAnimeXml(11)).Throws(new AniDbBannedException(DateTime.UtcNow.AddHours(1)));
            Mocker.GetMock<IAniDbHttpClient>().Setup(c => c.GetAnimeXml(12)).Throws(new AniDbException("boom"));
            Mocker.GetMock<IAniDbTitlesService>().Setup(t => t.GetTitles(It.Is<int>(i => i == 11 || i == 12))).Returns(new List<AniDbTitle>());

            Subject.SearchForNewSeries("x").Select(s => s.AniDbId).Should().Equal(9541);

            ExceptionVerification.ExpectedWarns(2);
        }

        [Test]
        public void should_reject_path_like_search_terms()
        {
            Assert.Throws<InvalidSearchTermException>(() => Subject.SearchForNewSeries(@"C:\Anime\Attack on Titan"));
        }

        [Test]
        public void should_still_return_results_when_anilist_batch_fails()
        {
            Mocker.GetMock<IAniListClient>().Setup(a => a.GetMediaBatch(It.IsAny<IEnumerable<int>>())).Throws(new AniListException("down"));

            var result = Subject.SearchForNewSeriesByAniDbId(9541);

            result.Should().ContainSingle();
            result[0].Images.Should().BeEmpty();

            ExceptionVerification.ExpectedWarns(1);
        }
    }
}
