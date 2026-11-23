using System.Collections.Generic;
using System.Linq;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Core.Datastore.Events;
using NzbDrone.Core.MetadataSource.Tmdb;
using NzbDrone.Core.Tv;
using NzbDrone.Core.WatchOrders;
using NzbDrone.SignalR;
using NzbDrone.Test.Common;
using Sonarr.Api.V5.WatchOrders;
using Sonarr.Http.REST;

namespace NzbDrone.Api.Test.v5.WatchOrders
{
    [TestFixture]
    public class WatchOrderControllerFixture : TestBase<WatchOrderController>
    {
        private Series _inOrder;
        private Series _other;

        [SetUp]
        public void Setup()
        {
            _inOrder = new Series { Id = 1, AniDbId = 7525, Monitored = false };
            _other = new Series { Id = 2, AniDbId = 9134, Monitored = false };

            Mocker.GetMock<IBroadcastSignalRMessage>().SetupGet(b => b.IsConnected).Returns(true);

            Mocker.GetMock<IWatchOrderService>()
                  .Setup(w => w.MonitorOrder(5))
                  .Returns(new MonitorOrderResult { ChangedEpisodeIds = new List<int> { 10, 11 }, SeriesIds = new List<int> { 1 } });

            Mocker.GetMock<ISeriesService>()
                  .Setup(s => s.GetSeries(It.IsAny<IEnumerable<int>>()))
                  .Returns<IEnumerable<int>>(ids => new[] { _inOrder, _other }.Where(s => ids.Contains(s.Id)).ToList());

            Mocker.GetMock<IEpisodeService>()
                  .Setup(e => e.GetEpisodes(It.IsAny<IEnumerable<int>>()))
                  .Returns<IEnumerable<int>>(ids => ids.Select(i => new Episode { Id = i, SeriesId = 1, Monitored = true }).ToList());
        }

        [Test]
        public void should_broadcast_every_changed_episode()
        {
            Subject.Monitor(5);

            Mocker.GetMock<IBroadcastSignalRMessage>()
                  .Verify(b => b.BroadcastMessage(It.Is<SignalRMessage>(m => m.Name == "episode" && m.Action == ModelAction.Updated && m.Version == 5)), Times.Exactly(2));
        }

        [Test]
        public void should_monitor_entries_with_episodes_in_the_order_and_leave_others()
        {
            Subject.Monitor(5);

            Mocker.GetMock<ISeriesService>()
                  .Verify(s => s.UpdateSeries(It.Is<Series>(x => x.Id == 1 && x.Monitored), false, true), Times.Once());
            Mocker.GetMock<ISeriesService>()
                  .Verify(s => s.UpdateSeries(It.Is<Series>(x => x.Id == 2), It.IsAny<bool>(), It.IsAny<bool>()), Times.Never());
        }

        [Test]
        public void should_not_touch_entries_that_are_already_monitored()
        {
            _inOrder.Monitored = true;

            Subject.Monitor(5);

            Mocker.GetMock<ISeriesService>().Verify(s => s.UpdateSeries(It.IsAny<Series>(), It.IsAny<bool>(), It.IsAny<bool>()), Times.Never());
        }

        [Test]
        public void should_return_400_when_tmdb_is_not_configured_for_groups()
        {
            Mocker.GetMock<IWatchOrderService>().Setup(w => w.ListTmdbGroups(1)).Throws(new TmdbNotConfiguredException());

            var action = () => Subject.GetTmdbGroups(1);

            action.Should().Throw<BadRequestException>().Which.Content.Should().Be("TMDB API key is not configured");
        }

        [Test]
        public void should_return_400_when_tmdb_is_not_configured_for_import()
        {
            Mocker.GetMock<IWatchOrderService>().Setup(w => w.ImportTmdbGroup(1, "g")).Throws(new TmdbNotConfiguredException());

            var action = () => Subject.ImportTmdbGroup(new TmdbImportRequestResource { FranchiseId = 1, GroupId = "g" });

            action.Should().Throw<BadRequestException>().Which.Content.Should().Be("TMDB API key is not configured");
        }
    }
}
