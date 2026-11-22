using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using FizzWare.NBuilder;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Core.Franchises;
using NzbDrone.Core.IndexerSearch.Definitions;
using NzbDrone.Core.Languages;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Tv;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.ParserTests.ParsingServiceTests
{
    [TestFixture]
    public class MapFixture : TestBase<ParsingService>
    {
        private Series _series;
        private List<Episode> _episodes;
        private ParsedEpisodeInfo _parsedEpisodeInfo;
        private SingleEpisodeSearchCriteria _singleEpisodeSearchCriteria;

        [SetUp]
        public void Setup()
        {
            _series = Builder<Series>.CreateNew()
                .With(s => s.Title = "30 Stone")
                .With(s => s.CleanTitle = "stone")
                .With(s => s.FranchiseId = 0)
                .Build();

            _episodes = Builder<Episode>.CreateListOfSize(1)
                                        .All()
                                        .With(e => e.AirDate = DateTime.Today.ToString(Episode.AIR_DATE_FORMAT))
                                        .Build()
                                        .ToList();

            _parsedEpisodeInfo = new ParsedEpisodeInfo
            {
                SeriesTitle = _series.Title,
                SeriesTitleInfo = new SeriesTitleInfo(),
                SeasonNumbers = [1],
                EpisodeNumbers = [1],
                Languages = [Language.English]
            };

            _singleEpisodeSearchCriteria = new SingleEpisodeSearchCriteria
            {
                Series = _series,
                EpisodeNumber = _episodes.First().EpisodeNumber,
                SeasonNumber = _episodes.First().SeasonNumber,
                Episodes = _episodes
            };

            Mocker.SetConstant<IFranchiseEpisodeResolver>(Mocker.Resolve<FranchiseEpisodeResolver>());

            Mocker.GetMock<IEpisodeService>()
                  .Setup(s => s.GetEpisodeBySeries(It.IsAny<int>()))
                  .Returns(new List<Episode>());

            Mocker.GetMock<ISeriesService>()
                  .Setup(s => s.FindByImdbId(It.IsAny<string>()))
                  .Returns(new List<Series>());

            Mocker.GetMock<ISeriesService>()
                  .Setup(s => s.FindAllByTitle(It.IsAny<string>()))
                  .Returns(new List<Series>());

            Mocker.GetMock<ISeriesService>()
                  .Setup(s => s.FindAllByTitle(It.IsAny<string>(), It.IsAny<int>()))
                  .Returns(new List<Series>());
        }

        private void GivenMatchBySeriesTitle()
        {
            Mocker.GetMock<ISeriesService>()
                  .Setup(s => s.FindAllByTitle(It.IsAny<string>()))
                  .Returns(new List<Series> { _series });
        }

        private void GivenIndexedSeries(Expression<Func<IAnimeTitleIndex, List<int>>> lookup)
        {
            Mocker.GetMock<IAnimeTitleIndex>()
                  .Setup(lookup)
                  .Returns(new List<int> { _series.Id });

            Mocker.GetMock<ISeriesService>()
                  .Setup(s => s.FindSeries(It.IsAny<IEnumerable<int>>()))
                  .Returns(new List<Series> { _series });
        }

        private void GivenMatchByTvdbId()
        {
            Mocker.GetMock<ISeriesService>()
                  .Setup(s => s.FindByTvdbId(It.IsAny<int>()))
                  .Returns(_series);
        }

        private void GivenParseResultSeriesDoesntMatchSearchCriteria()
        {
            _parsedEpisodeInfo.SeriesTitle = "Another Name";
        }

        [Test]
        public void should_lookup_series_by_name()
        {
            GivenMatchBySeriesTitle();

            Subject.Map(_parsedEpisodeInfo, _series.TvdbId, _series.ImdbId);

            Mocker.GetMock<ISeriesService>()
                  .Verify(v => v.FindAllByTitle(It.IsAny<string>()), Times.Once());
        }

        [Test]
        public void should_use_tvdbid_when_series_title_lookup_fails()
        {
            GivenMatchByTvdbId();

            Subject.Map(_parsedEpisodeInfo, _series.TvdbId, _series.ImdbId);

            Mocker.GetMock<ISeriesService>()
                  .Verify(v => v.FindByTvdbId(It.IsAny<int>()), Times.Once());
        }

        [Test]
        public void should_use_search_criteria_series_title()
        {
            GivenMatchBySeriesTitle();

            Subject.Map(_parsedEpisodeInfo, _series.TvdbId, _series.ImdbId, _singleEpisodeSearchCriteria);

            Mocker.GetMock<ISeriesService>()
                  .Verify(v => v.FindAllByTitle(It.IsAny<string>()), Times.Never());
        }

        [Test]
        public void should_FindByTitle_when_search_criteria_matching_fails()
        {
            GivenParseResultSeriesDoesntMatchSearchCriteria();

            Subject.Map(_parsedEpisodeInfo, 10, null, _singleEpisodeSearchCriteria);

            Mocker.GetMock<ISeriesService>()
                  .Verify(v => v.FindAllByTitle(It.IsAny<string>()), Times.Once());
        }

        [Test]
        public void should_FindByTitle_using_year_when_FindByTitle_matching_fails()
        {
            GivenParseResultSeriesDoesntMatchSearchCriteria();

            _parsedEpisodeInfo.SeriesTitleInfo = new SeriesTitleInfo
            {
                Title = "Series Title 2017",
                TitleWithoutYear = "Series Title",
                Year = 2017
            };

            Mocker.GetMock<ISeriesService>()
                  .Setup(s => s.FindAllByTitle(_parsedEpisodeInfo.SeriesTitleInfo.TitleWithoutYear, _parsedEpisodeInfo.SeriesTitleInfo.Year))
                  .Returns(new List<Series> { _series });

            Subject.Map(_parsedEpisodeInfo, 10, null, _singleEpisodeSearchCriteria);

            Mocker.GetMock<ISeriesService>()
                  .Verify(v => v.FindAllByTitle(It.IsAny<string>(), It.IsAny<int>()), Times.Once());
        }

        [Test]
        public void should_FindByTvdbId_when_search_criteria_and_FindByTitle_matching_fails()
        {
            GivenParseResultSeriesDoesntMatchSearchCriteria();

            Subject.Map(_parsedEpisodeInfo, 10, null, _singleEpisodeSearchCriteria);

            Mocker.GetMock<ISeriesService>()
                  .Verify(v => v.FindByTvdbId(It.IsAny<int>()), Times.Once());
        }

        [Test]
        public void should_FindByImdbId_when_search_criteria_and_FindByTitle_matching_fails()
        {
            GivenParseResultSeriesDoesntMatchSearchCriteria();

            Subject.Map(_parsedEpisodeInfo, 0, "tt12345", _singleEpisodeSearchCriteria);

            Mocker.GetMock<ISeriesService>()
                .Verify(v => v.FindByImdbId(It.IsAny<string>()), Times.Once());
        }

        [Test]
        public void should_not_FindByImdbId_when_search_criteria_and_FindByTitle_matching_fails_and_tvdb_id_is_specified()
        {
            GivenParseResultSeriesDoesntMatchSearchCriteria();

            Subject.Map(_parsedEpisodeInfo, 10, "tt12345", _singleEpisodeSearchCriteria);

            Mocker.GetMock<ISeriesService>()
                .Verify(v => v.FindByImdbId(It.IsAny<string>()), Times.Never());
        }

        [Test]
        public void should_use_year_when_looking_up_by_all_titles_in_release_title()
        {
            var alias = "Series Alias";
            var title = "Series Title";

            _parsedEpisodeInfo.SeriesTitle = $"Series Title AKA Series Alias {_series.Year}";
            _parsedEpisodeInfo.SeriesTitleInfo.AllTitles = [
                title,
                alias
            ];
            _parsedEpisodeInfo.SeriesTitleInfo.Year = _series.Year;

            Mocker.GetMock<ISeriesService>()
                .Setup(s => s.FindAllByTitle(title, _series.Year))
                .Returns(new List<Series> { _series });

            var result = Subject.Map(_parsedEpisodeInfo, 0, "", null);

            result.Series.Should().Be(_series);
        }

        [Test]
        public void should_use_title_with_year_when_looking_up_by_all_titles_in_release_title()
        {
            var alias = "Series Alias";
            var title = "Series Title";

            _parsedEpisodeInfo.SeriesTitle = $"Series Title AKA Series Alias {_series.Year}";
            _parsedEpisodeInfo.SeriesTitleInfo.AllTitles = [
                title,
                alias
            ];
            _parsedEpisodeInfo.SeriesTitleInfo.Year = _series.Year;

            Mocker.GetMock<ISeriesService>()
                .Setup(s => s.FindAllByTitle($"{title} {_series.Year}"))
                .Returns(new List<Series> { _series });

            var result = Subject.Map(_parsedEpisodeInfo, 0, "", null);

            result.Series.Should().Be(_series);
        }

        [Test]
        public void should_match_series_by_alternate_title_when_clean_title_does_not_match()
        {
            GivenIndexedSeries(i => i.FindByTitle(It.IsAny<string>()));

            var result = Subject.Map(_parsedEpisodeInfo, 0, imdbId: null);

            result.Series.Should().Be(_series);
            result.SeriesMatchType.Should().Be(SeriesMatchType.Title);

            Mocker.GetMock<IAnimeTitleIndex>()
                  .Verify(v => v.FindByFranchiseTitle(It.IsAny<string>()), Times.Never());
        }

        [Test]
        public void should_match_franchise_root_entry_by_franchise_title_when_no_entry_title_matches()
        {
            GivenIndexedSeries(i => i.FindByFranchiseTitle(It.IsAny<string>()));

            var result = Subject.Map(_parsedEpisodeInfo, 0, imdbId: null);

            result.Series.Should().Be(_series);
            result.SeriesMatchType.Should().Be(SeriesMatchType.Title);

            Mocker.GetMock<ISeriesService>()
                  .Verify(v => v.FindAllByTitle(It.IsAny<string>(), It.IsAny<int>()), Times.Never());
        }

        [Test]
        public void should_match_series_without_year_after_alternate_and_franchise_titles_fail()
        {
            _parsedEpisodeInfo.SeriesTitleInfo.Year = _series.Year;

            Mocker.GetMock<ISeriesService>()
                  .Setup(s => s.FindAllByTitle(It.IsAny<string>(), _series.Year))
                  .Returns(new List<Series> { _series });

            var result = Subject.Map(_parsedEpisodeInfo, 0, imdbId: null);

            result.Series.Should().Be(_series);

            Mocker.GetMock<IAnimeTitleIndex>()
                  .Verify(v => v.FindByTitle(It.IsAny<string>()), Times.AtLeastOnce());
            Mocker.GetMock<IAnimeTitleIndex>()
                  .Verify(v => v.FindByFranchiseTitle(It.IsAny<string>()), Times.AtLeastOnce());
        }

        [Test]
        public void should_report_ambiguous_series_when_title_matches_multiple_series()
        {
            var otherSeries = Builder<Series>.CreateNew()
                                             .With(s => s.Id = 2)
                                             .Build();

            Mocker.GetMock<ISeriesService>()
                  .Setup(s => s.FindAllByTitle(It.IsAny<string>()))
                  .Returns(new List<Series> { _series, otherSeries });

            var result = Subject.Map(_parsedEpisodeInfo, 0, imdbId: null);

            result.Series.Should().BeNull();
            result.AmbiguousSeries.Should().BeEquivalentTo(new[] { _series, otherSeries });
        }

        [Test]
        public void should_match_by_id_when_title_matches_multiple_series()
        {
            var otherSeries = Builder<Series>.CreateNew()
                                             .With(s => s.Id = 2)
                                             .Build();

            _series.TvdbId = 81189;

            Mocker.GetMock<ISeriesService>()
                  .Setup(s => s.FindAllByTitle(It.IsAny<string>()))
                  .Returns(new List<Series> { _series, otherSeries });

            Mocker.GetMock<ISeriesService>()
                  .Setup(s => s.FindByTvdbId(81189))
                  .Returns(_series);

            var result = Subject.Map(_parsedEpisodeInfo, 81189, imdbId: null);

            result.Series.Should().Be(_series);
            result.SeriesMatchType.Should().Be(SeriesMatchType.Id);
        }

        [Test]
        public void should_select_series_by_title_when_multiple_series_share_an_imdb_id()
        {
            var otherSeries = Builder<Series>.CreateNew()
                                             .With(s => s.Id = 2)
                                             .With(s => s.CleanTitle = "otherseries")
                                             .Build();

            _series.CleanTitle = "30stone";

            Mocker.GetMock<ISeriesService>()
                  .Setup(s => s.FindByImdbId("tt0496424"))
                  .Returns(new List<Series> { otherSeries, _series });

            var result = Subject.Map(_parsedEpisodeInfo, 0, "tt0496424");

            result.Series.Should().Be(_series);
        }

        [Test]
        public void should_report_ambiguous_series_when_multiple_series_share_an_imdb_id_and_title_does_not_match()
        {
            var series = Builder<Series>.CreateNew()
                                        .With(s => s.Id = 2)
                                        .With(s => s.CleanTitle = "seriesa")
                                        .Build();

            var otherSeries = Builder<Series>.CreateNew()
                                             .With(s => s.Id = 3)
                                             .With(s => s.CleanTitle = "seriesb")
                                             .Build();

            Mocker.GetMock<ISeriesService>()
                  .Setup(s => s.FindByImdbId("tt0496424"))
                  .Returns(new List<Series> { series, otherSeries });

            var result = Subject.Map(_parsedEpisodeInfo, 0, "tt0496424");

            result.Series.Should().BeNull();
            result.AmbiguousSeries.Should().BeEquivalentTo(new[] { series, otherSeries });
        }

        [Test]
        public void should_pick_first_main_story_entry_when_title_matches_entries_of_one_franchise()
        {
            var first = new Series { Id = 1, AniDbId = 11, FranchiseId = 7 };
            var second = new Series { Id = 2, AniDbId = 12, FranchiseId = 7 };

            Mocker.GetMock<ISeriesService>()
                  .Setup(s => s.FindAllByTitle(It.IsAny<string>()))
                  .Returns(new List<Series> { second, first });

            Mocker.GetMock<IAnimeTitleIndex>()
                  .Setup(i => i.GetMainStoryChain(7))
                  .Returns(new List<MainStoryEntry> { new(11, 1, 12, 0), new(12, 2, 12, 12) });

            var result = Subject.Map(_parsedEpisodeInfo, 0, imdbId: null);

            result.Series.Should().Be(first);
            result.AmbiguousSeries.Should().BeEmpty();
        }
    }
}
