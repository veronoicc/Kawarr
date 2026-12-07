using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using FizzWare.NBuilder;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.DecisionEngine;
using NzbDrone.Core.Indexers;
using NzbDrone.Core.IndexerSearch;
using NzbDrone.Core.IndexerSearch.Definitions;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.Test.IndexerSearchTests
{
    public class ReleaseSearchServiceFixture : CoreTest<ReleaseSearchService>
    {
        private Mock<IIndexer> _mockIndexer;
        private Series _xemSeries;
        private List<Episode> _xemEpisodes;

        [SetUp]
        public void SetUp()
        {
            _mockIndexer = Mocker.GetMock<IIndexer>();
            _mockIndexer.SetupGet(s => s.Definition).Returns(new IndexerDefinition { Id = 1 });
            _mockIndexer.SetupGet(s => s.SupportsSearch).Returns(true);

            Mocker.GetMock<IIndexerFactory>()
                  .Setup(s => s.AutomaticSearchEnabled(true))
                  .Returns(new List<IIndexer> { _mockIndexer.Object });

            Mocker.GetMock<IMakeDownloadDecision>()
                .Setup(s => s.GetSearchDecision(It.IsAny<List<Parser.Model.ReleaseInfo>>(), It.IsAny<SearchCriteriaBase>()))
                .Returns(new List<DownloadDecision>());

            _xemSeries = Builder<Series>.CreateNew()
                .With(v => v.Monitored = true)
                .Build();

            _xemEpisodes = new List<Episode>();

            Mocker.GetMock<ISeriesService>()
                .Setup(v => v.GetSeries(_xemSeries.Id))
                .Returns(_xemSeries);

            Mocker.GetMock<IEpisodeService>()
                .Setup(v => v.GetEpisodesBySeason(_xemSeries.Id, It.IsAny<int>()))
                .Returns<int, int>((i, j) => _xemEpisodes.Where(d => d.SeasonNumber == j).ToList());
        }

        private void WithEpisode(int seasonNumber, int episodeNumber, string airDate = null)
        {
            var episode = Builder<Episode>.CreateNew()
                .With(v => v.SeriesId == _xemSeries.Id)
                .With(v => v.Series == _xemSeries)
                .With(v => v.SeasonNumber, seasonNumber)
                .With(v => v.EpisodeNumber, episodeNumber)
                .With(v => v.AbsoluteEpisodeNumber, (seasonNumber * 100) + episodeNumber)
                .With(v => v.AirDate = airDate ?? $"{2000 + seasonNumber}-{(episodeNumber % 12) + 1:00}-05")
                .With(v => v.AirDateUtc = DateTime.ParseExact(v.AirDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal).ToUniversalTime())
                .With(v => v.Monitored = true)
                .Build();

            _xemEpisodes.Add(episode);
        }

        private void WithEpisodes()
        {
            WithEpisode(1, 12);
            WithEpisode(1, 13);
            WithEpisode(2, 1);
            WithEpisode(2, 2);
            WithEpisode(2, 3);
            WithEpisode(2, 4);
            WithEpisode(3, 1);
            WithEpisode(3, 2);
            WithEpisode(4, 1);
            WithEpisode(4, 2);
            WithEpisode(4, 3);
            WithEpisode(5, 1);

            WithEpisode(7, 1);
            WithEpisode(7, 2);
        }

        private List<SearchCriteriaBase> WatchForSearchCriteria()
        {
            var result = new List<SearchCriteriaBase>();

            _mockIndexer.Setup(v => v.Fetch(It.IsAny<AnimeEpisodeSearchCriteria>()))
                .Callback<AnimeEpisodeSearchCriteria>(s => result.Add(s))
                .ReturnsAsync(new List<Parser.Model.ReleaseInfo>());

            _mockIndexer.Setup(v => v.Fetch(It.IsAny<AnimeSeasonSearchCriteria>()))
                .Callback<AnimeSeasonSearchCriteria>(s => result.Add(s))
                .ReturnsAsync(new List<Parser.Model.ReleaseInfo>());

            return result;
        }

        [Test]
        public async Task Tags_IndexerTags_SeriesNoTags_IndexerNotIncluded()
        {
            _mockIndexer.SetupGet(s => s.Definition).Returns(new IndexerDefinition
            {
                Id = 1,
                Tags = new HashSet<int> { 3 }
            });

            WithEpisodes();

            var allCriteria = WatchForSearchCriteria();

            await Subject.EpisodeSearch(_xemEpisodes.First(), true, false);

            var criteria = allCriteria.OfType<AnimeEpisodeSearchCriteria>().ToList();

            criteria.Count.Should().Be(0);
        }

        [Test]
        public async Task Tags_IndexerNoTags_SeriesTags_IndexerIncluded()
        {
            _mockIndexer.SetupGet(s => s.Definition).Returns(new IndexerDefinition
            {
                Id = 1
            });

            _xemSeries = Builder<Series>.CreateNew()
                .With(v => v.Monitored = true)
                .With(v => v.Tags = new HashSet<int> { 3 })
                .Build();

            Mocker.GetMock<ISeriesService>()
                .Setup(v => v.GetSeries(_xemSeries.Id))
                .Returns(_xemSeries);

            WithEpisodes();

            var allCriteria = WatchForSearchCriteria();

            await Subject.EpisodeSearch(_xemEpisodes.First(), true, false);

            var criteria = allCriteria.OfType<AnimeEpisodeSearchCriteria>().ToList();

            criteria.Count.Should().Be(1);
        }

        [Test]
        public async Task Tags_IndexerAndSeriesTagsMatch_IndexerIncluded()
        {
            _mockIndexer.SetupGet(s => s.Definition).Returns(new IndexerDefinition
            {
                Id = 1,
                Tags = new HashSet<int> { 1, 2, 3 }
            });

            _xemSeries = Builder<Series>.CreateNew()
                .With(v => v.Monitored = true)
                .With(v => v.Tags = new HashSet<int> { 3, 4, 5 })
                .Build();

            Mocker.GetMock<ISeriesService>()
                .Setup(v => v.GetSeries(_xemSeries.Id))
                .Returns(_xemSeries);

            WithEpisodes();

            var allCriteria = WatchForSearchCriteria();

            await Subject.EpisodeSearch(_xemEpisodes.First(), true, false);

            var criteria = allCriteria.OfType<AnimeEpisodeSearchCriteria>().ToList();

            criteria.Count.Should().Be(1);
        }

        [Test]
        public async Task Tags_IndexerAndSeriesTagsMismatch_IndexerNotIncluded()
        {
            _mockIndexer.SetupGet(s => s.Definition).Returns(new IndexerDefinition
            {
                Id = 1,
                Tags = new HashSet<int> { 1, 2, 3 }
            });

            _xemSeries = Builder<Series>.CreateNew()
                .With(v => v.Monitored = true)
                .With(v => v.Tags = new HashSet<int> { 4, 5, 6 })
                .Build();

            Mocker.GetMock<ISeriesService>()
                .Setup(v => v.GetSeries(_xemSeries.Id))
                .Returns(_xemSeries);

            WithEpisodes();

            var allCriteria = WatchForSearchCriteria();

            await Subject.EpisodeSearch(_xemEpisodes.First(), true, false);

            var criteria = allCriteria.OfType<AnimeEpisodeSearchCriteria>().ToList();

            criteria.Count.Should().Be(0);
        }

        [Test]
        public async Task season_search_for_anime_completed_season_should_search_packs_only()
        {
            WithEpisodes();
            _xemEpisodes.ForEach(e => e.EpisodeFileId = 0);

            var allCriteria = WatchForSearchCriteria();

            await Subject.SeasonSearch(_xemSeries.Id, 1, false, false, true, false);

            allCriteria.OfType<AnimeSeasonSearchCriteria>().Should().NotBeEmpty();
            allCriteria.OfType<AnimeEpisodeSearchCriteria>().Should().BeEmpty();
        }

        [Test]
        public async Task season_search_for_anime_should_not_search_episodes_when_final_episode_airs_within_24_hours()
        {
            WithEpisodes();
            _xemEpisodes.ForEach(e => e.EpisodeFileId = 0);

            var season1 = _xemEpisodes.Where(e => e.SeasonNumber == 1).OrderBy(e => e.EpisodeNumber).ToList();
            season1[season1.Count - 1].AirDateUtc = DateTime.UtcNow.AddHours(6);

            var allCriteria = WatchForSearchCriteria();

            await Subject.SeasonSearch(_xemSeries.Id, 1, false, false, true, false);

            allCriteria.OfType<AnimeSeasonSearchCriteria>().Should().NotBeEmpty();
            allCriteria.OfType<AnimeEpisodeSearchCriteria>().Should().BeEmpty();
        }

        [Test]
        public async Task season_search_for_anime_should_use_full_season_to_judge_completed_when_searching_a_subset()
        {
            WithEpisodes();
            _xemEpisodes.ForEach(e => e.EpisodeFileId = 0);

            var season1 = _xemEpisodes.Where(e => e.SeasonNumber == 1).OrderBy(e => e.EpisodeNumber).ToList();
            season1[season1.Count - 1].AirDateUtc = DateTime.UtcNow.AddDays(5);
            var subset = season1.Where(e => e.AirDateUtc.Value.Before(DateTime.UtcNow)).ToList();

            var allCriteria = WatchForSearchCriteria();

            await Subject.SeasonSearch(_xemSeries.Id, 1, subset, false, true, false);

            allCriteria.OfType<AnimeEpisodeSearchCriteria>().Should().NotBeEmpty();
        }

        [Test]
        public async Task season_search_for_anime_airing_season_should_search_aired_episodes()
        {
            WithEpisodes();
            _xemEpisodes.ForEach(e => e.EpisodeFileId = 0);

            var season1 = _xemEpisodes.Where(e => e.SeasonNumber == 1).OrderBy(e => e.EpisodeNumber).ToList();
            season1[0].AirDateUtc = DateTime.UtcNow.AddDays(-1);
            season1[1].AirDateUtc = DateTime.UtcNow.AddDays(5);

            var allCriteria = WatchForSearchCriteria();

            await Subject.SeasonSearch(_xemSeries.Id, 1, false, false, true, false);

            var episodeCriteria = allCriteria.OfType<AnimeEpisodeSearchCriteria>().ToList();
            episodeCriteria.Should().HaveCount(1);
            episodeCriteria.ForEach(c => c.IsSeasonSearch.Should().BeTrue());
        }

        [Test]
        public async Task season_search_for_anime_airing_should_search_for_each_monitored_aired_episode()
        {
            WithEpisodes();
            _xemEpisodes.ForEach(e => e.EpisodeFileId = 0);

            var season1 = _xemEpisodes.Where(e => e.SeasonNumber == 1).OrderBy(e => e.EpisodeNumber).ToList();
            season1[0].AirDateUtc = DateTime.UtcNow.AddDays(-1);
            season1[season1.Count - 1].AirDateUtc = DateTime.UtcNow.AddDays(5);

            var allCriteria = WatchForSearchCriteria();

            await Subject.SeasonSearch(_xemSeries.Id, 1, true, false, true, false);

            var criteria = allCriteria.OfType<AnimeEpisodeSearchCriteria>().ToList();

            criteria.Count.Should().Be(season1.Count(e => e.AirDateUtc.Value.Before(DateTime.UtcNow)));
        }

        [Test]
        public async Task season_search_for_anime_airing_should_not_search_for_unmonitored_episodes()
        {
            WithEpisodes();
            _xemEpisodes.ForEach(e => e.Monitored = false);
            _xemEpisodes.ForEach(e => e.EpisodeFileId = 0);

            var season1 = _xemEpisodes.Where(e => e.SeasonNumber == 1).OrderBy(e => e.EpisodeNumber).ToList();
            season1[0].AirDateUtc = DateTime.UtcNow.AddDays(-1);
            season1[season1.Count - 1].AirDateUtc = DateTime.UtcNow.AddDays(5);

            var allCriteria = WatchForSearchCriteria();

            await Subject.SeasonSearch(_xemSeries.Id, 1, false, true, true, false);

            var criteria = allCriteria.OfType<AnimeEpisodeSearchCriteria>().ToList();

            criteria.Count.Should().Be(0);
        }

        [Test]
        public async Task season_search_for_anime_should_not_search_for_unaired_episodes()
        {
            WithEpisodes();
            _xemEpisodes.ForEach(e => e.AirDateUtc = DateTime.UtcNow.AddDays(5));
            _xemEpisodes.ForEach(e => e.EpisodeFileId = 0);

            var seasonNumber = 1;
            var allCriteria = WatchForSearchCriteria();

            await Subject.SeasonSearch(_xemSeries.Id, seasonNumber, false, false, true, false);

            var criteria = allCriteria.OfType<AnimeEpisodeSearchCriteria>().ToList();

            criteria.Count.Should().Be(0);
        }

        [Test]
        public async Task season_search_for_anime_should_not_search_for_episodes_with_files()
        {
            WithEpisodes();
            _xemEpisodes.ForEach(e => e.EpisodeFileId = 1);

            var seasonNumber = 1;
            var allCriteria = WatchForSearchCriteria();

            await Subject.SeasonSearch(_xemSeries.Id, seasonNumber, true, false, true, false);

            var criteria = allCriteria.OfType<AnimeEpisodeSearchCriteria>().ToList();

            criteria.Count.Should().Be(0);
        }

        [Test]
        public async Task season_search_for_anime_airing_should_set_isSeasonSearch_flag()
        {
            WithEpisodes();
            _xemEpisodes.ForEach(e => e.EpisodeFileId = 0);

            var season1 = _xemEpisodes.Where(e => e.SeasonNumber == 1).OrderBy(e => e.EpisodeNumber).ToList();
            season1[0].AirDateUtc = DateTime.UtcNow.AddDays(-1);
            season1[season1.Count - 1].AirDateUtc = DateTime.UtcNow.AddDays(5);

            var allCriteria = WatchForSearchCriteria();

            await Subject.SeasonSearch(_xemSeries.Id, 1, true, false, true, false);

            var criteria = allCriteria.OfType<AnimeEpisodeSearchCriteria>().ToList();

            criteria.Should().NotBeEmpty();
            criteria.ForEach(c => c.IsSeasonSearch.Should().BeTrue());
        }

        [Test]
        public async Task season_search_for_anime_should_search_for_each_monitored_season()
        {
            WithEpisodes();
            _xemEpisodes.ForEach(e => e.EpisodeFileId = 0);

            var seasonNumber = 1;
            var allCriteria = WatchForSearchCriteria();

            await Subject.SeasonSearch(_xemSeries.Id, seasonNumber, true, false, true, false);

            var criteria = allCriteria.OfType<AnimeSeasonSearchCriteria>().ToList();

            var episodesForSeason1 = _xemEpisodes.Where(e => e.SeasonNumber == seasonNumber);
            criteria.Count.Should().Be(episodesForSeason1.Select(e => e.SeasonNumber).Distinct().Count());
        }

        [Test]
        public async Task season_search_for_anime_should_not_search_for_unmonitored_season()
        {
            WithEpisodes();
            _xemEpisodes.ForEach(e => e.Monitored = false);
            _xemEpisodes.ForEach(e => e.EpisodeFileId = 0);

            var seasonNumber = 1;
            var allCriteria = WatchForSearchCriteria();

            await Subject.SeasonSearch(_xemSeries.Id, seasonNumber, false, true, true, false);

            var criteria = allCriteria.OfType<AnimeSeasonSearchCriteria>().ToList();

            criteria.Count.Should().Be(0);
        }

        [Test]
        public async Task season_search_for_anime_should_not_search_for_unaired_season()
        {
            WithEpisodes();
            _xemEpisodes.ForEach(e => e.AirDateUtc = DateTime.UtcNow.AddDays(5));
            _xemEpisodes.ForEach(e => e.EpisodeFileId = 0);

            var seasonNumber = 1;
            var allCriteria = WatchForSearchCriteria();

            await Subject.SeasonSearch(_xemSeries.Id, seasonNumber, false, false, true, false);

            var criteria = allCriteria.OfType<AnimeSeasonSearchCriteria>().ToList();

            criteria.Count.Should().Be(0);
        }

        [Test]
        public async Task season_search_for_anime_should_not_search_for_season_with_files()
        {
            WithEpisodes();
            _xemEpisodes.ForEach(e => e.EpisodeFileId = 1);

            var seasonNumber = 1;
            var allCriteria = WatchForSearchCriteria();

            await Subject.SeasonSearch(_xemSeries.Id, seasonNumber, true, false, true, false);

            var criteria = allCriteria.OfType<AnimeSeasonSearchCriteria>().ToList();

            criteria.Count.Should().Be(0);
        }

        [Test]
        public async Task episode_search_should_use_romaji_and_english_titles()
        {
            _xemSeries.TitleRomaji = "Shingeki no Kyojin";
            _xemSeries.TitleEnglish = "Attack on Titan";
            _xemSeries.Title = "Something Else";
            WithEpisodes();

            var allCriteria = WatchForSearchCriteria();

            await Subject.EpisodeSearch(_xemEpisodes.First(), true, false);

            var criteria = allCriteria.OfType<AnimeEpisodeSearchCriteria>().Single();

            criteria.SceneTitles.Should().Equal("Shingeki no Kyojin", "Attack on Titan");
            criteria.AbsoluteEpisodeNumber.Should().Be(112);
        }

        [Test]
        public async Task episode_search_should_deduplicate_titles_by_cleaned_title()
        {
            _xemSeries.TitleRomaji = "Steins;Gate";
            _xemSeries.TitleEnglish = "Steins Gate";
            WithEpisodes();

            var allCriteria = WatchForSearchCriteria();

            await Subject.EpisodeSearch(_xemEpisodes.First(), true, false);

            var criteria = allCriteria.OfType<AnimeEpisodeSearchCriteria>().Single();

            criteria.SceneTitles.Should().Equal("Steins;Gate");
        }

        [Test]
        public async Task episode_search_should_fall_back_to_title_without_anime_titles()
        {
            _xemSeries.TitleRomaji = null;
            _xemSeries.TitleEnglish = null;
            WithEpisodes();

            var allCriteria = WatchForSearchCriteria();

            await Subject.EpisodeSearch(_xemEpisodes.First(), true, false);

            allCriteria.OfType<AnimeEpisodeSearchCriteria>().Single().SceneTitles.Should().Equal(_xemSeries.Title);
        }

        [Test]
        public async Task episode_search_for_special_should_use_anime_episode_criteria_with_anidb_ids()
        {
            _xemSeries.AniDbId = 9541;
            WithEpisode(0, 1);
            _xemEpisodes.First().AbsoluteEpisodeNumber = null;
            _xemEpisodes.First().AniDbEpisodeId = 126577;

            var allCriteria = WatchForSearchCriteria();

            await Subject.EpisodeSearch(_xemEpisodes.First(), true, false);

            allCriteria.Should().ContainSingle().Which.Should().BeOfType<AnimeEpisodeSearchCriteria>();

            var criteria = (AnimeEpisodeSearchCriteria)allCriteria.Single();

            criteria.AniDbId.Should().Be(9541);
            criteria.AniDbEpisodeId.Should().Be(126577);
            criteria.SeasonNumber.Should().Be(0);
        }

        [Test]
        public async Task should_search_special_by_fractional_number()
        {
            WithEpisode(0, 1);
            _xemEpisodes.First().AbsoluteEpisodeNumber = null;
            _xemEpisodes.First().FractionalNumber = 12.5m;

            var allCriteria = WatchForSearchCriteria();

            await Subject.EpisodeSearch(_xemEpisodes.First(), true, false);

            var criteria = allCriteria.OfType<AnimeEpisodeSearchCriteria>().Single();

            criteria.FractionalNumber.Should().Be(12.5m);
            criteria.EpisodeText.Should().Be("12.5");
        }

        [Test]
        public async Task should_use_at_most_two_titles()
        {
            _xemSeries.TitleRomaji = "Shingeki no Kyojin";
            _xemSeries.TitleEnglish = "Attack on Titan";
            _xemSeries.Titles = Enumerable.Range(1, 9)
                .Select(i => new AnimeTitle { Title = $"Alias {i}", Language = "x-unk", Type = AnimeTitleType.Synonym })
                .ToList();
            WithEpisodes();
            _xemEpisodes.ForEach(e => e.EpisodeFileId = 0);

            var allCriteria = WatchForSearchCriteria();

            await Subject.SeasonSearch(_xemSeries.Id, 1, false, false, true, false);

            allCriteria.Should().NotBeEmpty();
            allCriteria.Should().OnlyContain(c => c.SceneTitles.Count == 2);
        }

        [Test]
        public async Task season_search_should_search_season_zero_episodes_individually_without_batch()
        {
            WithEpisode(0, 1);
            WithEpisode(0, 2);
            _xemEpisodes.ForEach(e => e.EpisodeFileId = 0);

            var allCriteria = WatchForSearchCriteria();

            await Subject.SeasonSearch(_xemSeries.Id, 0, false, false, true, false);

            allCriteria.OfType<AnimeSeasonSearchCriteria>().Should().BeEmpty();
            allCriteria.OfType<AnimeEpisodeSearchCriteria>().Should().HaveCount(2);
        }

        [TestCase(SeriesStatusType.Ended, AniDbEpisodeType.Regular, 1)]
        [TestCase(SeriesStatusType.Ended, AniDbEpisodeType.Special, 0)]
        [TestCase(SeriesStatusType.Continuing, AniDbEpisodeType.Regular, 0)]
        public async Task season_search_should_search_undated_monitored_episode_only_for_ended_series_regular_episodes(SeriesStatusType status, AniDbEpisodeType type, int expected)
        {
            _xemSeries.Status = status;
            WithEpisode(1, 1);
            _xemEpisodes.ForEach(e =>
            {
                e.EpisodeFileId = 0;
                e.AirDateUtc = null;
                e.AvailableAtUtc = null;
                e.EpisodeType = type;
            });

            var allCriteria = WatchForSearchCriteria();

            await Subject.SeasonSearch(_xemSeries.Id, 1, false, true, false, false);

            allCriteria.OfType<AnimeSeasonSearchCriteria>().Should().HaveCount(expected);
            allCriteria.OfType<AnimeEpisodeSearchCriteria>().Should().BeEmpty();
        }

        [Test]
        public async Task season_search_should_pass_anidb_id_to_batch_criteria()
        {
            _xemSeries.AniDbId = 9541;
            WithEpisodes();
            _xemEpisodes.ForEach(e => e.EpisodeFileId = 0);

            var allCriteria = WatchForSearchCriteria();

            await Subject.SeasonSearch(_xemSeries.Id, 1, false, false, true, false);

            allCriteria.OfType<AnimeSeasonSearchCriteria>().Should().ContainSingle().Which.AniDbId.Should().Be(9541);
        }
    }
}
