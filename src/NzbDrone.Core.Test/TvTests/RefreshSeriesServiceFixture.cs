using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FizzWare.NBuilder;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.AutoTagging;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.Exceptions;
using NzbDrone.Core.Franchises;
using NzbDrone.Core.Languages;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.Messaging.Events;
using NzbDrone.Core.MetadataSource;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Core.Tv;
using NzbDrone.Core.Tv.Commands;
using NzbDrone.Core.Tv.Events;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.TvTests
{
    [TestFixture]
    public class RefreshSeriesServiceFixture : CoreTest<RefreshSeriesService>
    {
        private Series _series;

        [SetUp]
        public void Setup()
        {
            var season1 = Builder<Season>.CreateNew()
                                         .With(s => s.SeasonNumber = 1)
                                         .Build();

            _series = Builder<Series>.CreateNew()
                                     .With(s => s.Status = SeriesStatusType.Continuing)
                                     .With(s => s.Language = Language.English)
                                     .With(s => s.MainTitleOverride = null)
                                     .With(s => s.Seasons = new List<Season>
                                                            {
                                                                season1
                                                            })
                                     .Build();

            Mocker.GetMock<ISeriesService>()
                  .Setup(s => s.GetSeries(_series.Id))
                  .Returns(_series);

            Mocker.GetMock<IProvideSeriesInfo>()
                  .Setup(s => s.GetSeriesInfo(It.IsAny<int>()))
                  .Callback<int>(p => { throw new SeriesNotFoundException(p); });

            Mocker.GetMock<IAutoTaggingService>()
                .Setup(s => s.GetTagChanges(_series))
                .Returns(new AutoTaggingChanges());
        }

        private void GivenNewSeriesInfo(Series series)
        {
            Mocker.GetMock<IProvideSeriesInfo>()
                  .Setup(s => s.GetSeriesInfo(_series.AniDbId))
                  .Returns(new Tuple<Series, List<Episode>>(series, new List<Episode>()));
        }

        [Test]
        public void should_monitor_new_seasons_automatically_if_monitor_new_items_is_all()
        {
            _series.MonitorNewItems = NewItemMonitorTypes.All;

            var newSeriesInfo = _series.JsonClone();
            newSeriesInfo.Seasons.Add(Builder<Season>.CreateNew()
                                         .With(s => s.SeasonNumber = 2)
                                         .Build());

            GivenNewSeriesInfo(newSeriesInfo);

            Subject.Execute(new RefreshSeriesCommand(new List<int> { _series.Id }));

            Mocker.GetMock<ISeriesService>()
                .Verify(v => v.UpdateSeries(It.Is<Series>(s => s.Seasons.Count == 2 && s.Seasons.Single(season => season.SeasonNumber == 2).Monitored == true), It.IsAny<bool>(), It.IsAny<bool>()));
        }

        [Test]
        public void should_not_monitor_new_seasons_automatically_if_monitor_new_items_is_none()
        {
            _series.MonitorNewItems = NewItemMonitorTypes.None;

            var newSeriesInfo = _series.JsonClone();
            newSeriesInfo.Seasons.Add(Builder<Season>.CreateNew()
                .With(s => s.SeasonNumber = 2)
                .Build());

            GivenNewSeriesInfo(newSeriesInfo);

            Subject.Execute(new RefreshSeriesCommand(new List<int> { _series.Id }));

            Mocker.GetMock<ISeriesService>()
                .Verify(v => v.UpdateSeries(It.Is<Series>(s => s.Seasons.Count == 2 && s.Seasons.Single(season => season.SeasonNumber == 2).Monitored == false), It.IsAny<bool>(), It.IsAny<bool>()));
        }

        [Test]
        public void should_not_monitor_new_special_season_automatically()
        {
            var series = _series.JsonClone();
            series.Seasons.Add(Builder<Season>.CreateNew()
                                         .With(s => s.SeasonNumber = 0)
                                         .Build());

            GivenNewSeriesInfo(series);

            Subject.Execute(new RefreshSeriesCommand(new List<int> { _series.Id }));

            Mocker.GetMock<ISeriesService>()
                .Verify(v => v.UpdateSeries(It.Is<Series>(s => s.Seasons.Count == 2 && s.Seasons.Single(season => season.SeasonNumber == 0).Monitored == false), It.IsAny<bool>(), It.IsAny<bool>()));
        }

        [Test]
        public void should_update_tmdb_id_if_changed()
        {
            var newSeriesInfo = _series.JsonClone();
            newSeriesInfo.TmdbId = _series.TmdbId + 1;

            GivenNewSeriesInfo(newSeriesInfo);

            Subject.Execute(new RefreshSeriesCommand(new List<int> { _series.Id }));

            Mocker.GetMock<ISeriesService>()
                .Verify(v => v.UpdateSeries(It.Is<Series>(s => s.TmdbId == newSeriesInfo.TmdbId), It.IsAny<bool>(), It.IsAny<bool>()));
        }

        [Test]
        public void should_recompute_franchise_numbering_then_arcs_after_refresh()
        {
            GivenNewSeriesInfo(_series.JsonClone());

            Subject.Execute(new RefreshSeriesCommand(new List<int> { _series.Id }));

            Mocker.GetMock<IAbsoluteNumberingService>().Verify(n => n.Recompute(_series.FranchiseId), Times.Once());
            Mocker.GetMock<IArcService>().Verify(a => a.Recompute(_series.Id), Times.Once());
        }

        [Test]
        public void should_not_fail_refresh_when_arc_recompute_fails()
        {
            GivenNewSeriesInfo(_series.JsonClone());
            Mocker.GetMock<IArcService>().Setup(a => a.Recompute(It.IsAny<int>())).Throws(new InvalidOperationException("boom"));

            Subject.Execute(new RefreshSeriesCommand(new List<int> { _series.Id }));

            Mocker.GetMock<IEventAggregator>().Verify(e => e.PublishEvent(It.IsAny<SeriesUpdatedEvent>()), Times.Once());
            ExceptionVerification.ExpectedWarns(1);
        }

        [Test]
        public void should_still_recompute_arcs_when_numbering_fails()
        {
            GivenNewSeriesInfo(_series.JsonClone());
            Mocker.GetMock<IAbsoluteNumberingService>().Setup(n => n.Recompute(It.IsAny<int>())).Throws(new InvalidOperationException("boom"));

            Subject.Execute(new RefreshSeriesCommand(new List<int> { _series.Id }));

            Mocker.GetMock<IArcService>().Verify(a => a.Recompute(_series.Id), Times.Once());
            ExceptionVerification.ExpectedWarns(1);
        }

        [Test]
        public void should_log_error_if_anidb_id_not_found()
        {
            Subject.Execute(new RefreshSeriesCommand(new List<int> { _series.Id }));

            Mocker.GetMock<ISeriesService>()
                .Verify(v => v.UpdateSeries(It.Is<Series>(s => s.Status == SeriesStatusType.Deleted), It.IsAny<bool>(), It.IsAny<bool>()), Times.Once());

            ExceptionVerification.ExpectedErrors(1);
        }

        [Test]
        public void should_mark_as_deleted_if_anidb_id_not_found()
        {
            Subject.Execute(new RefreshSeriesCommand(new List<int> { _series.Id }));

            Mocker.GetMock<ISeriesService>()
                .Verify(v => v.UpdateSeries(It.Is<Series>(s => s.Status == SeriesStatusType.Deleted), It.IsAny<bool>(), It.IsAny<bool>()), Times.Once());

            ExceptionVerification.ExpectedErrors(1);
        }

        [Test]
        public void should_not_remark_as_deleted_if_anidb_id_not_found()
        {
            _series.Status = SeriesStatusType.Deleted;

            Subject.Execute(new RefreshSeriesCommand(new List<int> { _series.Id }));

            Mocker.GetMock<ISeriesService>()
                .Verify(v => v.UpdateSeries(It.IsAny<Series>(), It.IsAny<bool>(), It.IsAny<bool>()), Times.Never());

            ExceptionVerification.ExpectedErrors(1);
        }

        [Test]
        public void should_recompute_franchise_after_refresh()
        {
            _series.FranchiseId = 4;
            GivenNewSeriesInfo(_series.JsonClone());

            Subject.Execute(new RefreshSeriesCommand(new List<int> { _series.Id }));

            Mocker.GetMock<IFranchiseService>().Verify(f => f.Recompute(4), Times.Once());
        }

        [Test]
        public void should_not_fail_the_refresh_when_franchise_recompute_fails()
        {
            _series.FranchiseId = 4;
            GivenNewSeriesInfo(_series.JsonClone());

            Mocker.GetMock<IFranchiseService>().Setup(f => f.Recompute(4)).Throws(new TimeoutException());

            Subject.Execute(new RefreshSeriesCommand(new List<int> { _series.Id }));

            Mocker.GetMock<IDiskScanService>().Verify(v => v.Scan(_series), Times.Once());
            ExceptionVerification.ExpectedWarns(1);
        }

        [Test]
        public void should_update_tvdb_id_from_mapping()
        {
            var newSeriesInfo = _series.JsonClone();
            newSeriesInfo.TvdbId = _series.TvdbId + 1;

            GivenNewSeriesInfo(newSeriesInfo);

            Subject.Execute(new RefreshSeriesCommand(new List<int> { _series.Id }));

            Mocker.GetMock<ISeriesService>()
                .Verify(v => v.UpdateSeries(It.Is<Series>(s => s.TvdbId == newSeriesInfo.TvdbId), It.IsAny<bool>(), It.IsAny<bool>()));
        }

        [Test]
        public void should_use_display_title_for_language_preference()
        {
            Mocker.GetMock<IConfigService>().SetupGet(c => c.TitleLanguage).Returns(TitleLanguage.English);

            var newSeriesInfo = _series.JsonClone();
            newSeriesInfo.TitleRomaji = "Romaji Title";
            newSeriesInfo.TitleEnglish = "English Title";

            GivenNewSeriesInfo(newSeriesInfo);

            Subject.Execute(new RefreshSeriesCommand(new List<int> { _series.Id }));

            Mocker.GetMock<ISeriesService>()
                .Verify(v => v.UpdateSeries(It.Is<Series>(s => s.Title == "English Title" && s.CleanTitle == "englishtitle"), It.IsAny<bool>(), It.IsAny<bool>()));
        }

        [Test]
        public void should_keep_main_title_override_and_user_settings()
        {
            _series.MainTitleOverride = "My Title";
            _series.AudioPreference = AudioPreference.Dub;
            _series.SkipFiller = true;
            _series.AbsoluteOffsetOverride = 24;

            GivenNewSeriesInfo(_series.JsonClone());

            Subject.Execute(new RefreshSeriesCommand(new List<int> { _series.Id }));

            Mocker.GetMock<ISeriesService>()
                .Verify(v => v.UpdateSeries(It.Is<Series>(s => s.Title == "My Title" && s.AudioPreference == AudioPreference.Dub && s.SkipFiller && s.AbsoluteOffsetOverride == 24), It.IsAny<bool>(), It.IsAny<bool>()));
        }

        [Test]
        public void should_keep_anilist_derived_values_when_new_info_lacks_them()
        {
            _series.BroadcastDay = DayOfWeek.Saturday;
            _series.BroadcastTimeJst = "00:00";
            _series.SourceMaterial = "MANGA";
            _series.AnimeSeason = AnimeSeason.Fall;

            var newSeriesInfo = _series.JsonClone();
            newSeriesInfo.BroadcastDay = null;
            newSeriesInfo.BroadcastTimeJst = null;
            newSeriesInfo.SourceMaterial = null;
            newSeriesInfo.AnimeSeason = AnimeSeason.Unknown;

            GivenNewSeriesInfo(newSeriesInfo);

            Subject.Execute(new RefreshSeriesCommand(new List<int> { _series.Id }));

            Mocker.GetMock<ISeriesService>()
                .Verify(v => v.UpdateSeries(It.Is<Series>(s => s.BroadcastDay == DayOfWeek.Saturday && s.BroadcastTimeJst == "00:00" && s.SourceMaterial == "MANGA" && s.AnimeSeason == AnimeSeason.Fall), It.IsAny<bool>(), It.IsAny<bool>()));
        }

        [Test]
        public void should_not_throw_if_duplicate_season_is_in_existing_info()
        {
            var newSeriesInfo = _series.JsonClone();
            newSeriesInfo.Seasons.Add(Builder<Season>.CreateNew()
                                         .With(s => s.SeasonNumber = 2)
                                         .Build());

            _series.Seasons.Add(Builder<Season>.CreateNew()
                                         .With(s => s.SeasonNumber = 2)
                                         .Build());

            _series.Seasons.Add(Builder<Season>.CreateNew()
                                         .With(s => s.SeasonNumber = 2)
                                         .Build());

            GivenNewSeriesInfo(newSeriesInfo);

            Subject.Execute(new RefreshSeriesCommand(new List<int> { _series.Id }));

            Mocker.GetMock<ISeriesService>()
                  .Verify(v => v.UpdateSeries(It.Is<Series>(s => s.Seasons.Count == 2), It.IsAny<bool>(), It.IsAny<bool>()));
        }

        [Test]
        public void should_filter_duplicate_seasons()
        {
            var newSeriesInfo = _series.JsonClone();
            newSeriesInfo.Seasons.Add(Builder<Season>.CreateNew()
                                         .With(s => s.SeasonNumber = 2)
                                         .Build());

            newSeriesInfo.Seasons.Add(Builder<Season>.CreateNew()
                                         .With(s => s.SeasonNumber = 2)
                                         .Build());

            GivenNewSeriesInfo(newSeriesInfo);

            Subject.Execute(new RefreshSeriesCommand(new List<int> { _series.Id }));

            Mocker.GetMock<ISeriesService>()
                  .Verify(v => v.UpdateSeries(It.Is<Series>(s => s.Seasons.Count == 2), It.IsAny<bool>(), It.IsAny<bool>()));
        }

        [Test]
        public void should_rescan_series_if_updating_fails()
        {
            Mocker.GetMock<IProvideSeriesInfo>()
                  .Setup(s => s.GetSeriesInfo(_series.AniDbId))
                  .Throws(new IOException());

            Subject.Execute(new RefreshSeriesCommand(new List<int> { _series.Id }));

            Mocker.GetMock<IDiskScanService>()
                  .Verify(v => v.Scan(_series), Times.Once());

            ExceptionVerification.ExpectedErrors(1);
        }

        [Test]
        public void should_not_rescan_series_if_updating_fails_with_series_not_found()
        {
            Mocker.GetMock<IProvideSeriesInfo>()
                  .Setup(s => s.GetSeriesInfo(_series.AniDbId))
                  .Throws(new SeriesNotFoundException(_series.Id));

            Subject.Execute(new RefreshSeriesCommand(new List<int> { _series.Id }));

            Mocker.GetMock<IDiskScanService>()
                  .Verify(v => v.Scan(_series), Times.Never());

            ExceptionVerification.ExpectedErrors(1);
        }

        [Test]
        public void should_update_tags_on_refreshed_series_when_refreshing_all_series()
        {
            var staleSeries = Builder<Series>.CreateNew()
                                             .With(s => s.Id = _series.Id)
                                             .Build();

            GivenNewSeriesInfo(_series.JsonClone());

            Mocker.GetMock<ISeriesService>()
                  .Setup(s => s.GetAllSeries())
                  .Returns(new List<Series> { staleSeries });

            Mocker.GetMock<ICheckIfSeriesShouldBeRefreshed>()
                  .Setup(s => s.ShouldRefresh(It.IsAny<Series>()))
                  .Returns(true);

            Mocker.GetMock<ISeriesService>()
                  .Setup(s => s.UpdateAutoTaggingTags(It.IsAny<Series>()))
                  .Returns(true);

            Subject.Execute(new RefreshSeriesCommand());

            Mocker.GetMock<ISeriesService>()
                  .Verify(v => v.UpdateAutoTaggingTags(_series), Times.Once());

            Mocker.GetMock<ISeriesService>()
                  .Verify(v => v.UpdateAutoTaggingTags(staleSeries), Times.Never());

            Mocker.GetMock<ISeriesService>()
                  .Verify(v => v.UpdateSeries(staleSeries, It.IsAny<bool>(), It.IsAny<bool>()), Times.Never());
        }
    }
}
