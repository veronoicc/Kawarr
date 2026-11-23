using System.Collections.Generic;
using System.Linq;
using FluentAssertions;
using Kawarr.Api.V5.Episodes;
using Microsoft.AspNetCore.Http.HttpResults;
using Moq;
using NUnit.Framework;
using NzbDrone.Core.Datastore;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.Tv;
using NzbDrone.Core.WatchOrders;
using NzbDrone.Test.Common;

namespace NzbDrone.Api.Test.v5.Episodes
{
    [TestFixture]
    public class EpisodeControllerFixture : TestBase<EpisodeController>
    {
        private Episode _episode;
        private Series _series;

        [SetUp]
        public void Setup()
        {
            _series = new Series { Id = 1 };
            _episode = new Episode
            {
                Id = 1,
                SeriesId = 1,
                EpisodeFileId = 2,
                EpisodeFile = new LazyLoaded<EpisodeFile>(null),
                Series = _series
            };

            Mocker.GetMock<ISeriesService>()
                  .Setup(s => s.GetSeries(It.IsAny<IEnumerable<int>>()))
                  .Returns(new List<Series> { _series });
        }

        [Test]
        public void should_return_episodes_without_file_when_episode_file_was_deleted()
        {
            Mocker.GetMock<IEpisodeService>()
                  .Setup(s => s.GetEpisodeBySeries(1))
                  .Returns(new List<Episode> { _episode });

            var result = Subject.GetEpisodes(1, null, new List<int>(), null, new[] { EpisodeSubresource.EpisodeFile });

            var episodes = result.Result.Should().BeOfType<Ok<List<EpisodeResource>>>().Subject.Value;
            episodes.Should().ContainSingle().Which.EpisodeFile.Should().BeNull();
        }

        [Test]
        public void should_fill_alternate_routes_from_the_franchise_watch_orders()
        {
            _series.FranchiseId = 7;

            Mocker.GetMock<IEpisodeService>()
                  .Setup(s => s.GetEpisodeBySeries(1))
                  .Returns(new List<Episode> { _episode, new Episode { Id = 3, SeriesId = 1, Series = _series, EpisodeFile = new LazyLoaded<EpisodeFile>(null) } });

            Mocker.GetMock<IWatchOrderService>()
                  .Setup(w => w.GetAlternateEpisodes(7))
                  .Returns(new Dictionary<int, List<string>> { { 3, new List<string> { "True Route" } } });

            var result = Subject.GetEpisodes(1, null, new List<int>(), null, null);

            var episodes = result.Result.Should().BeOfType<Ok<List<EpisodeResource>>>().Subject.Value;
            episodes.Single(e => e.Id == 1).AlternateRoutes.Should().BeNull();
            episodes.Single(e => e.Id == 3).AlternateRoutes.Should().Equal("True Route");
        }

        [Test]
        public void should_look_up_watch_orders_once_per_franchise_for_a_list()
        {
            _series.FranchiseId = 7;
            Mocker.GetMock<IEpisodeService>()
                  .Setup(s => s.GetEpisodeBySeries(1))
                  .Returns(new List<Episode> { _episode, new Episode { Id = 3, SeriesId = 1, Series = _series, EpisodeFile = new LazyLoaded<EpisodeFile>(null) } });
            Mocker.GetMock<IWatchOrderService>()
                  .Setup(w => w.GetAlternateEpisodes(7))
                  .Returns(new Dictionary<int, List<string>>());

            Subject.GetEpisodes(1, null, new List<int>(), null, null);

            Mocker.GetMock<IWatchOrderService>().Verify(w => w.GetAlternateEpisodes(7), Times.Once());
        }

        [Test]
        public void should_return_episode_without_file_when_episode_file_was_deleted()
        {
            Mocker.GetMock<IEpisodeService>()
                  .Setup(s => s.GetEpisode(1))
                  .Returns(_episode);

            var result = Subject.GetResourceByIdWithErrorHandler(1);

            result.Result.Should().BeOfType<Ok<EpisodeResource>>().Subject.Value.EpisodeFile.Should().BeNull();
        }

        [Test]
        public void should_fill_alternate_routes_when_fetching_by_id()
        {
            _series.FranchiseId = 7;
            Mocker.GetMock<IEpisodeService>().Setup(s => s.GetEpisode(1)).Returns(_episode);
            Mocker.GetMock<IWatchOrderService>()
                  .Setup(w => w.GetAlternateEpisodes(7))
                  .Returns(new Dictionary<int, List<string>> { { 1, new List<string> { "TV Ending" } } });

            var result = Subject.GetResourceByIdWithErrorHandler(1);

            result.Result.Should().BeOfType<Ok<EpisodeResource>>().Subject.Value.AlternateRoutes.Should().Equal("TV Ending");
        }
    }
}
