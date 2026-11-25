using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using FluentAssertions;
using NUnit.Framework;

namespace NzbDrone.Integration.Test.ApiTests
{
    [TestFixture]
    public class SeriesFixture : IntegrationTest
    {
        [Test]
        [Order(0)]
        public void add_series_with_tags_should_store_them()
        {
            EnsureNoSeries(ShingekiAniDbId, ShingekiTitle);
            var tag = EnsureTag("abc");

            var series = Series.Lookup("anidb:" + ShingekiAniDbId).Single();

            series.QualityProfileId = 1;
            series.Path = Path.Combine(SeriesRootFolder, series.Title);
            series.Tags = new HashSet<int>();
            series.Tags.Add(tag.Id);

            var result = Series.Post(series);

            result.Should().NotBeNull();
            result.Tags.Should().Equal(tag.Id);
        }

        [Test]
        [Order(0)]
        public void add_series_without_profileid_should_return_badrequest()
        {
            EnsureNoSeries(ShingekiAniDbId, ShingekiTitle);

            var series = Series.Lookup("anidb:" + ShingekiAniDbId).Single();

            series.Path = Path.Combine(SeriesRootFolder, series.Title);

            Series.InvalidPost(series);
        }

        [Test]
        [Order(0)]
        public void add_series_without_path_should_return_badrequest()
        {
            EnsureNoSeries(ShingekiAniDbId, ShingekiTitle);

            var series = Series.Lookup("anidb:" + ShingekiAniDbId).Single();

            series.QualityProfileId = 1;

            Series.InvalidPost(series);
        }

        [Test]
        [Order(1)]
        public void add_series()
        {
            EnsureNoSeries(ShingekiAniDbId, ShingekiTitle);

            var series = Series.Lookup("anidb:" + ShingekiAniDbId).Single();

            series.QualityProfileId = 1;
            series.Path = Path.Combine(SeriesRootFolder, series.Title);

            var result = Series.Post(series);

            result.Should().NotBeNull();
            result.Id.Should().NotBe(0);
            result.QualityProfileId.Should().Be(1);
            result.Path.Should().Be(Path.Combine(SeriesRootFolder, series.Title));
        }

        [Test]
        [Order(2)]
        public void get_all_series()
        {
            EnsureSeries(ShingekiAniDbId, ShingekiTitle);
            EnsureSeries(FrierenAniDbId, FrierenTitle);

            Series.All().Should().NotBeNullOrEmpty();
            Series.All().Should().Contain(v => v.AniDbId == FrierenAniDbId);
            Series.All().Should().Contain(v => v.AniDbId == ShingekiAniDbId);
        }

        [Test]
        [Order(2)]
        public void get_series_by_id()
        {
            var series = EnsureSeries(ShingekiAniDbId, ShingekiTitle);

            var result = Series.Get(series.Id);

            result.AniDbId.Should().Be(ShingekiAniDbId);
        }

        [Test]
        public void get_series_by_unknown_id_should_return_404()
        {
            var result = Series.InvalidGet(1000000);
        }

        [Test]
        [Order(2)]
        public void update_series_profile_id()
        {
            var series = EnsureSeries(ShingekiAniDbId, ShingekiTitle);

            var profileId = 1;
            if (series.QualityProfileId == profileId)
            {
                profileId = 2;
            }

            series.QualityProfileId = profileId;

            var result = Series.Put(series);

            Series.Get(series.Id).QualityProfileId.Should().Be(profileId);
        }

        [Test]
        [Order(3)]
        public void update_series_monitored()
        {
            var series = EnsureSeries(ShingekiAniDbId, ShingekiTitle, false);

            series.Monitored.Should().BeFalse();
            series.Seasons.First().Monitored.Should().BeFalse();

            series.Monitored = true;
            series.Seasons.ForEach(season =>
            {
                season.Monitored = true;
            });

            var result = Series.Put(series);

            result.Monitored.Should().BeTrue();
            result.Seasons.First().Monitored.Should().BeTrue();
        }

        [Test]
        [Order(3)]
        public void update_series_tags()
        {
            var series = EnsureSeries(ShingekiAniDbId, ShingekiTitle);
            var tag = EnsureTag("abc");

            if (series.Tags.Contains(tag.Id))
            {
                series.Tags.Remove(tag.Id);

                var result = Series.Put(series);
                Series.Get(series.Id).Tags.Should().NotContain(tag.Id);
            }
            else
            {
                series.Tags.Add(tag.Id);

                var result = Series.Put(series);
                Series.Get(series.Id).Tags.Should().Contain(tag.Id);
            }
        }

        [Test]
        [Order(4)]
        public void delete_series()
        {
            var series = EnsureSeries(ShingekiAniDbId, ShingekiTitle);

            Series.Get(series.Id).Should().NotBeNull();

            Series.Delete(series.Id);

            Series.All().Should().NotContain(v => v.AniDbId == ShingekiAniDbId);
        }

        [Test]
        public void update_series_without_movefiles_should_update_path_immediately()
        {
            var series = EnsureSeries(ShingekiAniDbId, ShingekiTitle);

            var newPath = GetTempDirectory("NewSeriesPath");
            series.Path = newPath;

            Series.Put(series, moveFiles: false);

            var result = Series.Get(series.Id);

            result.Path.Should().Be(newPath);
            result.PendingPath.Should().BeNullOrEmpty();
        }

        [Test]
        public void update_series_with_movefiles_should_broadcast_persisted_state_not_requested_path()
        {
            var series = EnsureSeries(ShingekiAniDbId, ShingekiTitle);

            var oldPath = series.Path;
            var destinationPath = GetTempDirectory("Moved");

            series.Path = destinationPath;

            ConnectSignalR().Wait();

            Series.Put(series, moveFiles: true);

            WaitForCompletion(() => SignalRMessages.Any(m =>
                m.Name == "series" &&
                m.Body is JsonElement body &&
                body.TryGetProperty("resource", out var resource) &&
                resource.TryGetProperty("path", out var resourcePath) &&
                resourcePath.GetString() == oldPath &&
                resource.TryGetProperty("pendingPath", out var resourcePendingPath) &&
                resourcePendingPath.GetString() == destinationPath));

            Commands.WaitAll();
        }
    }
}
