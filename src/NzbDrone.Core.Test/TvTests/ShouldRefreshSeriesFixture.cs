using System;
using FizzWare.NBuilder;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Core.MetadataSource.AniDb;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Core.Tv;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.TvTests
{
    [TestFixture]
    public class ShouldRefreshSeriesFixture : CoreTest<ShouldRefreshSeries>
    {
        private Series _series;

        [SetUp]
        public void Setup()
        {
            _series = Builder<Series>.CreateNew()
                                     .With(s => s.AniDbId = 7525)
                                     .With(s => s.Status = SeriesStatusType.Continuing)
                                     .With(s => s.LastAired = DateTime.UtcNow.AddDays(-2))
                                     .With(s => s.LastInfoSync = DateTime.UtcNow.AddDays(-1))
                                     .Build();

            GivenCacheAge(TimeSpan.FromHours(30));
        }

        private void GivenCacheAge(TimeSpan age)
        {
            Mocker.GetMock<IAniDbCacheRepository>()
                  .Setup(c => c.FindByAniDbId(7525))
                  .Returns(AniDbCache.Create(7525, "<anime id=\"7525\"/>", DateTime.UtcNow - age));
        }

        [Test]
        public void should_refresh_airing_series_when_cache_older_than_24_hours()
        {
            Subject.ShouldRefresh(_series).Should().BeTrue();
        }

        [Test]
        public void should_not_refresh_airing_series_when_cache_younger_than_24_hours()
        {
            GivenCacheAge(TimeSpan.FromHours(23));

            Subject.ShouldRefresh(_series).Should().BeFalse();
        }

        [Test]
        public void should_refresh_airing_series_without_cache_row()
        {
            Mocker.GetMock<IAniDbCacheRepository>()
                  .Setup(c => c.FindByAniDbId(7525))
                  .Returns((AniDbCache)null);

            Subject.ShouldRefresh(_series).Should().BeTrue();
        }

        [Test]
        public void should_refresh_upcoming_series_when_cache_older_than_24_hours()
        {
            _series.Status = SeriesStatusType.Upcoming;
            _series.LastAired = null;

            Subject.ShouldRefresh(_series).Should().BeTrue();
        }

        [Test]
        public void should_refresh_ended_series_that_aired_within_30_days()
        {
            _series.Status = SeriesStatusType.Ended;
            _series.LastAired = DateTime.UtcNow.AddDays(-10);

            Subject.ShouldRefresh(_series).Should().BeTrue();
        }

        [Test]
        public void should_not_refresh_series_that_ended_more_than_30_days_ago_before_a_week_passed()
        {
            _series.Status = SeriesStatusType.Ended;
            _series.LastAired = DateTime.UtcNow.AddDays(-31);
            _series.LastInfoSync = DateTime.UtcNow.AddDays(-6);

            Subject.ShouldRefresh(_series).Should().BeFalse();
        }

        [Test]
        public void should_refresh_any_series_when_last_sync_older_than_a_week()
        {
            _series.Status = SeriesStatusType.Ended;
            _series.LastAired = DateTime.UtcNow.AddYears(-5);
            _series.LastInfoSync = DateTime.UtcNow.AddDays(-8);

            Subject.ShouldRefresh(_series).Should().BeTrue();
        }

        [Test]
        public void should_refresh_series_that_was_never_synced()
        {
            _series.LastInfoSync = null;

            Subject.ShouldRefresh(_series).Should().BeTrue();
        }

        [Test]
        public void should_not_refresh_deleted_series_before_a_week_passed()
        {
            _series.Status = SeriesStatusType.Deleted;
            _series.LastAired = DateTime.UtcNow.AddYears(-5);
            _series.LastInfoSync = DateTime.UtcNow.AddDays(-2);

            Subject.ShouldRefresh(_series).Should().BeFalse();
        }

        [Test]
        public void should_refresh_when_the_check_fails()
        {
            Mocker.GetMock<IAniDbCacheRepository>()
                  .Setup(c => c.FindByAniDbId(It.IsAny<int>()))
                  .Throws(new InvalidOperationException("db"));

            Subject.ShouldRefresh(_series).Should().BeTrue();

            ExceptionVerification.ExpectedErrors(1);
        }
    }
}
