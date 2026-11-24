using System.Collections.Generic;
using System.Linq;
using FluentAssertions;
using Kawarr.Api.V5.Episodes;
using Kawarr.Api.V5.WatchOrders;
using Kawarr.Http;
using Kawarr.Http.REST;
using Moq;
using NUnit.Framework;
using NzbDrone.Core.Datastore.Events;
using NzbDrone.Core.MetadataSource.AniDb;
using NzbDrone.Core.MetadataSource.Tmdb;
using NzbDrone.Core.Tv;
using NzbDrone.Core.WatchOrders;
using NzbDrone.SignalR;
using NzbDrone.Test.Common;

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
            _inOrder = new Series { Id = 1, AniDbId = 9541, Title = "Shingeki no Kyojin", Monitored = false };
            _other = new Series { Id = 2, AniDbId = 10944, Monitored = false };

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

            Mocker.GetMock<IEpisodeService>()
                  .Setup(e => e.GetEpisodesBySeries(It.IsAny<List<int>>()))
                  .Returns(new List<Episode>());
        }

        private static WatchOrder Order(int id, params (int Aid, string Epno)[] items)
        {
            return new WatchOrder
            {
                Id = id,
                FranchiseId = 1,
                Name = "Mine",
                Kind = WatchOrderKind.Custom,
                Items = items.Select((x, i) => new WatchOrderItem { Position = i, AniDbId = x.Aid, AniDbEpisodeNumber = x.Epno }).ToList()
            };
        }

        private void GivenFranchiseEntries(params Series[] entries)
        {
            Mocker.GetMock<ISeriesService>().Setup(s => s.FindByFranchiseId(1)).Returns(entries.ToList());
        }

        [Test]
        public void should_broadcast_every_changed_episode()
        {
            Subject.Monitor(5);

            Mocker.GetMock<IBroadcastSignalRMessage>()
                  .Verify(b => b.BroadcastMessage(It.Is<SignalRMessage>(m => m.Name == "episode" && m.Action == ModelAction.Updated && m.Version == 5)), Times.Exactly(2));
        }

        [Test]
        public void should_carry_alternate_routes_on_the_monitor_response_and_broadcast()
        {
            _inOrder.FranchiseId = 7;
            Mocker.GetMock<IWatchOrderService>()
                  .Setup(w => w.GetAlternateEpisodes(7))
                  .Returns(new Dictionary<int, List<string>> { { 10, new List<string> { "True Route" } } });

            var result = Subject.Monitor(5);

            result.Value.Single(e => e.Id == 10).AlternateRoutes.Should().Equal("True Route");
            result.Value.Single(e => e.Id == 11).AlternateRoutes.Should().BeNull();
            Mocker.GetMock<IBroadcastSignalRMessage>()
                  .Verify(
                      b => b.BroadcastMessage(It.Is<SignalRMessage>(m => ((ResourceChangeMessage<EpisodeResource>)m.Body).Resource.AlternateRoutes != null)),
                      Times.Once());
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

        [Test]
        public void should_resolve_items_against_the_library()
        {
            GivenFranchiseEntries(_inOrder);
            Mocker.GetMock<IWatchOrderService>().Setup(w => w.Get(5)).Returns(Order(5, (9541, "1"), (9541, "s1"), (9541, "2"), (10944, "1")));
            Mocker.GetMock<IWatchOrderService>().Setup(w => w.GetDefault(1)).Returns(new WatchOrder { Id = 5 });
            Mocker.GetMock<IEpisodeService>()
                  .Setup(e => e.GetEpisodesBySeries(It.IsAny<List<int>>()))
                  .Returns(new List<Episode>
                  {
                      new Episode { Id = 10, SeriesId = 1, SeasonNumber = 1, EpisodeNumber = 1, AniDbEpisodeNumber = "1", Title = "One", Monitored = true, EpisodeFileId = 3, EpisodeFile = new NzbDrone.Core.Datastore.LazyLoaded<NzbDrone.Core.MediaFiles.EpisodeFile>(null) },
                      new Episode { Id = 11, SeriesId = 1, SeasonNumber = 0, EpisodeNumber = 1, AniDbEpisodeNumber = "S1", Title = "Special" },
                      new Episode { Id = 12, SeriesId = 1, SeasonNumber = 1, EpisodeNumber = 2, AniDbEpisodeNumber = null, Title = "Two" }
                  });
            Mocker.GetMock<IAniDbTitlesService>()
                  .Setup(t => t.GetTitles(10944))
                  .Returns(new List<AniDbTitle> { new AniDbTitle { Type = "main", Title = "Sequel" } });

            var items = Subject.Get(5).Value.Items;

            items.Select(i => i.EpisodeId).Should().Equal(10, 11, 12, null);
            items.Select(i => i.InLibrary).Should().Equal(true, true, true, false);
            items.Select(i => i.SeriesTitle).Should().Equal("Shingeki no Kyojin", "Shingeki no Kyojin", "Shingeki no Kyojin", "Sequel");
            items[3].SeriesId.Should().BeNull();
            Subject.Get(5).Value.IsDefault.Should().BeTrue();
        }

        [Test]
        public void should_not_fail_when_an_aid_or_episode_number_is_listed_twice()
        {
            var duplicate = new Series { Id = 3, AniDbId = 9541, Title = "Shingeki no Kyojin again" };
            GivenFranchiseEntries(_inOrder, duplicate);
            Mocker.GetMock<IWatchOrderService>().Setup(w => w.Get(5)).Returns(Order(5, (9541, "1")));
            Mocker.GetMock<IEpisodeService>()
                  .Setup(e => e.GetEpisodesBySeries(It.IsAny<List<int>>()))
                  .Returns(new List<Episode>
                  {
                      new Episode { Id = 10, SeriesId = 1, EpisodeNumber = 1, AniDbEpisodeNumber = "1" },
                      new Episode { Id = 13, SeriesId = 1, EpisodeNumber = 1, AniDbEpisodeNumber = "1" }
                  });

            var action = () => Subject.Get(5);

            action.Should().NotThrow();
            Subject.Get(5).Value.Items.Single().EpisodeId.Should().Be(10);
        }

        [Test]
        public void should_create_a_custom_order_from_the_posted_items()
        {
            GivenFranchiseEntries(_inOrder);
            Mocker.GetMock<IWatchOrderService>()
                  .Setup(w => w.CreateCustom(1, "Mine", true, It.IsAny<List<WatchOrderItem>>()))
                  .Returns(Order(6, (9541, "2"), (9541, "1")));

            var result = Subject.Create(new WatchOrderCreateResource
            {
                FranchiseId = 1,
                Name = "Mine",
                IsRoute = true,
                Items = new List<WatchOrderItemResource>
                {
                    new WatchOrderItemResource { AniDbId = 9541, AniDbEpisodeNumber = "2", Note = "x" },
                    new WatchOrderItemResource { AniDbId = 9541, AniDbEpisodeNumber = "1" }
                }
            });

            Mocker.GetMock<IWatchOrderService>().Verify(
                w => w.CreateCustom(1, "Mine", true, It.Is<List<WatchOrderItem>>(i => i.Select(x => x.AniDbEpisodeNumber).SequenceEqual(new[] { "2", "1" }) && i[0].Note == "x")),
                Times.Once());
            result.Value.Id.Should().Be(6);
            result.Value.Items.Select(i => i.AniDbEpisodeNumber).Should().Equal("2", "1");
        }

        [Test]
        public void should_update_a_custom_order_by_route_id()
        {
            GivenFranchiseEntries(_inOrder);
            Mocker.GetMock<IWatchOrderService>()
                  .Setup(w => w.UpdateCustom(It.Is<WatchOrder>(o => o.Id == 6 && o.Name == "Renamed" && o.IsRoute), It.IsAny<List<WatchOrderItem>>()))
                  .Returns(Order(6, (9541, "3")));

            var result = Subject.Update(6, new WatchOrderResource
            {
                Name = "Renamed",
                IsRoute = true,
                Items = new List<WatchOrderItemResource> { new WatchOrderItemResource { AniDbId = 9541, AniDbEpisodeNumber = "3" } }
            });

            result.Value.Items.Single().AniDbEpisodeNumber.Should().Be("3");
        }

        [Test]
        public void should_copy_with_the_name_from_the_request()
        {
            GivenFranchiseEntries(_inOrder);
            Mocker.GetMock<IWatchOrderService>().Setup(w => w.CopyAsCustom(5, "Mine - Copy")).Returns(Order(7, (9541, "1")));

            var result = Subject.Copy(5, new WatchOrderCopyResource { Name = "Mine - Copy" });

            result.Value.Id.Should().Be(7);
            Mocker.GetMock<IWatchOrderService>().Verify(w => w.CopyAsCustom(5, "Mine - Copy"), Times.Once());
        }

        [Test]
        public void should_pass_a_missing_copy_name_to_the_service_to_reject()
        {
            Mocker.GetMock<IWatchOrderService>().Setup(w => w.CopyAsCustom(5, string.Empty)).Throws(new BadRequestException("A watch order needs a name"));

            var action = () => Subject.Copy(5, new WatchOrderCopyResource());

            action.Should().Throw<BadRequestException>();
        }
    }
}
