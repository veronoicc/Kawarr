using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Serializer;
using NzbDrone.Core.Community;
using NzbDrone.Core.Exceptions;
using NzbDrone.Core.Franchises;
using NzbDrone.Core.MetadataSource.Tmdb;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Core.Tv;
using NzbDrone.Core.Tv.Events;
using NzbDrone.Core.WatchOrders;

namespace NzbDrone.Core.Test.WatchOrders
{
    [TestFixture]
    public class WatchOrderServiceFixture : DbTest<WatchOrderRepository, WatchOrder>
    {
        private const int Tv = 9541;
        private const int Sequel = 10944;

        private Franchise _franchise;
        private Franchise _other;
        private List<Series> _entries;
        private List<Episode> _episodes;
        private WatchOrderService _service;
        private List<CommunityWatchOrder> _community;
        private FranchiseRepository _franchises;

        [SetUp]
        public void Setup()
        {
            _franchises = Mocker.Resolve<FranchiseRepository>();
            _franchise = Db.Insert(new Franchise { Title = "Attack on Titan", RootAniDbId = Tv });
            _other = Db.Insert(new Franchise { Title = "Other", RootAniDbId = 1 });

            _entries = new List<Series>
            {
                new Series { Id = 1, AniDbId = Tv, FranchiseId = _franchise.Id, TmdbId = 1429, FirstAired = new DateTime(2013, 4, 7) },
                new Series { Id = 2, AniDbId = Sequel, FranchiseId = _franchise.Id, TmdbId = 1429, FirstAired = new DateTime(2017, 4, 1) }
            };

            _episodes = new List<Episode>();

            // Inserted in a scrambled order: the release order must not depend on it
            _episodes.AddRange(Enumerable.Range(1, 13).Reverse().Select(n => Ep(2, 1, n, n.ToString(), new DateTime(2017, 4, 1).AddDays(7 * (n - 1)))));
            _episodes.AddRange(Enumerable.Range(1, 4).Reverse().Select(n => Ep(1, 0, n, "S" + n, new DateTime(2013, 9, 28).AddDays(34 * (n - 1)))));
            _episodes.AddRange(Enumerable.Range(1, 12).Reverse().Select(n => Ep(1, 1, n, n.ToString(), new DateTime(2013, 4, 7).AddDays(7 * (n - 1)))));

            Mocker.GetMock<ISeriesService>()
                  .Setup(s => s.FindByFranchiseId(_franchise.Id))
                  .Returns(() => _entries.ToList());
            Mocker.GetMock<IEpisodeService>()
                  .Setup(e => e.GetEpisodesBySeries(It.IsAny<List<int>>()))
                  .Returns<List<int>>(ids => _episodes.Where(e => ids.Contains(e.SeriesId)).ToList());

            _community = new List<CommunityWatchOrder>();
            Mocker.GetMock<ICommunityDataService>()
                  .Setup(c => c.GetWatchOrders())
                  .Returns(() => _community);

            _service = new WatchOrderService(
                Subject,
                Mocker.Resolve<WatchOrderItemRepository>(),
                _franchises,
                Mocker.GetMock<ISeriesService>().Object,
                Mocker.GetMock<IEpisodeService>().Object,
                Mocker.GetMock<ITmdbClient>().Object,
                Mocker.GetMock<ICommunityDataService>().Object,
                Mocker.GetMock<NzbDrone.Core.Messaging.Events.IEventAggregator>().Object);
        }

        private Episode Ep(int seriesId, int season, int number, string epno, DateTime? air)
        {
            return new Episode
            {
                Id = (seriesId * 1000) + (season * 100) + number,
                SeriesId = seriesId,
                SeasonNumber = season,
                EpisodeNumber = number,
                AniDbEpisodeNumber = epno,
                EpisodeType = season == 0 ? AniDbEpisodeType.Special : AniDbEpisodeType.Regular,
                AirDateUtc = air,
                Monitored = true,
                TmdbSeasonNumber = season == 0 ? (int?)null : seriesId,
                TmdbEpisodeNumber = season == 0 ? (int?)null : number
            };
        }

        private static WatchOrderItem Item(int aid, string epno) => new WatchOrderItem { AniDbId = aid, AniDbEpisodeNumber = epno };

        private static List<WatchOrderItem> Items(int aid, params string[] epnos) => epnos.Select(e => Item(aid, e)).ToList();

        private static List<string> Keys(WatchOrder order) => order.Items.Select(i => $"{i.AniDbId}:{i.AniDbEpisodeNumber}").ToList();

        private static CommunityWatchOrder Community(string id, bool isRoute, bool isDefault, int[] aniDbIds, params (int Aid, string Ep)[] items)
        {
            return new CommunityWatchOrder
            {
                Id = id,
                Name = id,
                IsRoute = isRoute,
                IsDefault = isDefault,
                AniDbIds = aniDbIds.ToList(),
                Items = items.Select(i => new CommunityWatchOrderItem { Aid = i.Aid, Ep = i.Ep }).ToList()
            };
        }

        [Test]
        public void should_compute_release_order_by_airdate()
        {
            _service.RecomputeReleaseOrder(_franchise.Id);

            var order = _service.GetForFranchise(_franchise.Id).Single();

            order.Kind.Should().Be(WatchOrderKind.Release);

            var expected = Enumerable.Range(1, 12).Select(n => $"{Tv}:{n}")
                                     .Concat(new[] { "S1", "S2", "S3", "S4" }.Select(s => $"{Tv}:{s}"))
                                     .Concat(Enumerable.Range(1, 13).Select(n => $"{Sequel}:{n}"));

            Keys(order).Should().Equal(expected);
            order.Items.Select(i => i.Position).Should().Equal(Enumerable.Range(0, 29));
        }

        [Test]
        public void should_sort_regular_before_special_on_a_tie_and_place_undated_by_entry_start()
        {
            var day = new DateTime(2013, 5, 1);

            _episodes.Clear();
            _episodes.Add(Ep(1, 0, 1, "S1", day));
            _episodes.Add(Ep(1, 1, 2, "2", day));
            _episodes.Add(Ep(1, 1, 3, "3", null));

            _service.RecomputeReleaseOrder(_franchise.Id);

            // Undated 3 sits at entry start (2013-04-07) + 3 days, before the dated ones
            Keys(_service.GetForFranchise(_franchise.Id).Single()).Should().Equal($"{Tv}:3", $"{Tv}:2", $"{Tv}:S1");
        }

        [Test]
        public void should_recompute_release_order_idempotently()
        {
            _service.RecomputeReleaseOrder(_franchise.Id);
            var first = _service.GetForFranchise(_franchise.Id).Single();

            _episodes.RemoveAll(e => e.SeriesId == 2 && e.EpisodeNumber > 1);
            _service.RecomputeReleaseOrder(_franchise.Id);
            _service.RecomputeReleaseOrder(_franchise.Id);

            var orders = _service.GetForFranchise(_franchise.Id);

            orders.Should().ContainSingle();
            orders[0].Id.Should().Be(first.Id);
            orders[0].Items.Should().HaveCount(17);
            Db.All<WatchOrderItem>().Should().HaveCount(17);
        }

        [Test]
        public void should_reject_editing_release_order()
        {
            _service.RecomputeReleaseOrder(_franchise.Id);
            var release = _service.GetForFranchise(_franchise.Id).Single();

            Action edit = () => _service.UpdateCustom(release, Items(Tv, "1"));

            edit.Should().Throw<BadRequestException>().WithMessage("Only custom watch orders can be edited");
        }

        [Test]
        public void should_not_delete_release_order()
        {
            _service.RecomputeReleaseOrder(_franchise.Id);

            Action delete = () => _service.Delete(_service.GetForFranchise(_franchise.Id).Single().Id);

            delete.Should().Throw<BadRequestException>();
        }

        [Test]
        public void should_mark_tv_ep12_alternate_when_true_route_is_default()
        {
            var route = _service.CreateCustom(_franchise.Id, "TV Ending", true, Items(Tv, Enumerable.Range(1, 12).Select(n => n.ToString()).ToArray()));
            var trueRoute = _service.CreateCustom(
                _franchise.Id,
                "True Route",
                false,
                Items(Tv, Enumerable.Range(1, 11).Select(n => n.ToString()).Concat(new[] { "S1", "S2", "S3", "S4" }).ToArray())
                    .Concat(Items(Sequel, Enumerable.Range(1, 13).Select(n => n.ToString()).ToArray())).ToList());

            _franchise.DefaultWatchOrderId = trueRoute.Id;
            _franchises.Update(_franchise);

            _service.GetDefault(_franchise.Id).Id.Should().Be(trueRoute.Id);

            var alternate = _service.GetAlternateEpisodes(_franchise.Id);

            alternate.Should().HaveCount(1);
            alternate[_episodes.Single(e => e.SeriesId == 1 && e.AniDbEpisodeNumber == "12").Id].Should().Equal("TV Ending");
            route.IsRoute.Should().BeTrue();
        }

        [Test]
        public void should_default_to_release_order_without_choice_or_community_order()
        {
            _service.RecomputeReleaseOrder(_franchise.Id);
            _service.CreateCustom(_franchise.Id, "Mine", false, Items(Tv, "1"));

            _service.GetDefault(_franchise.Id).Kind.Should().Be(WatchOrderKind.Release);
        }

        [Test]
        public void should_default_to_first_community_non_route_order()
        {
            _service.RecomputeReleaseOrder(_franchise.Id);
            Subject.Insert(new WatchOrder { FranchiseId = _franchise.Id, Name = "Route", Kind = WatchOrderKind.Community, IsRoute = true, SourceRef = "r", UpdatedAt = DateTime.UtcNow });
            var community = Subject.Insert(new WatchOrder { FranchiseId = _franchise.Id, Name = "Community", Kind = WatchOrderKind.Community, SourceRef = "c", UpdatedAt = DateTime.UtcNow });

            _service.GetDefault(_franchise.Id).Id.Should().Be(community.Id);
        }

        [Test]
        public void should_monitor_exactly_order_episodes()
        {
            _episodes.Single(e => e.SeriesId == 1 && e.AniDbEpisodeNumber == "1").Monitored = false;
            _episodes.Single(e => e.SeriesId == 1 && e.AniDbEpisodeNumber == "2").Monitored = true;
            _episodes.Where(e => e.SeriesId == 2).ToList().ForEach(e => e.Monitored = false);

            // 1 is unmonitored now (must become monitored), S1 monitored but outside the order (must become unmonitored); 99 is not in the library
            var order = _service.CreateCustom(_franchise.Id, "Pick", false, new[] { Item(Tv, "1"), Item(Tv, "2"), Item(Sequel, "1"), Item(Tv, "99") }.ToList());

            var monitored = new List<int>();
            var unmonitored = new List<int>();
            var expectedUnmonitored = _episodes.Where(e => e.Monitored && e.Id != Id(1, "2")).Select(e => e.Id).ToList();

            Mocker.GetMock<IEpisodeService>()
                  .Setup(e => e.SetMonitored(It.IsAny<IEnumerable<int>>(), It.IsAny<bool>()))
                  .Callback<IEnumerable<int>, bool>((ids, on) => (on ? monitored : unmonitored).AddRange(ids));

            _service.MonitorOrder(order.Id);

            monitored.Should().BeEquivalentTo(new[] { Id(1, "1"), Id(2, "1") });
            unmonitored.Should().BeEquivalentTo(expectedUnmonitored);
            unmonitored.Should().Contain(Id(1, "S1"));
        }

        private int Id(int seriesId, string epno) => _episodes.Single(e => e.SeriesId == seriesId && e.AniDbEpisodeNumber == epno).Id;

        [Test]
        public void should_survive_entry_removal()
        {
            var order = _service.CreateCustom(_franchise.Id, "Keep", false, Items(Tv, "1", "S1").Concat(Items(Sequel, "1")).ToList());
            _service.RecomputeReleaseOrder(_franchise.Id);

            // The sequel entry leaves the library
            _entries.RemoveAll(s => s.AniDbId == Sequel);
            _episodes.RemoveAll(e => e.SeriesId == 2);
            _service.RecomputeReleaseOrder(_franchise.Id);

            Keys(_service.Get(order.Id)).Should().Equal($"{Tv}:1", $"{Tv}:S1", $"{Sequel}:1");
            _service.GetForFranchise(_franchise.Id).Single(o => o.Kind == WatchOrderKind.Release).Items.Should().OnlyContain(i => i.AniDbId == Tv);
        }

        [Test]
        public void should_update_custom_order_replacing_items_and_renumbering_positions()
        {
            var order = _service.CreateCustom(_franchise.Id, "Mine", false, Items(Tv, "1", "2", "3"));

            order.Name = "Renamed";
            order.IsRoute = true;
            _service.UpdateCustom(order, Items(Tv, "3", "1"));

            var stored = _service.Get(order.Id);

            stored.Name.Should().Be("Renamed");
            stored.IsRoute.Should().BeTrue();
            Keys(stored).Should().Equal($"{Tv}:3", $"{Tv}:1");
            stored.Items.Select(i => i.Position).Should().Equal(0, 1);
        }

        [Test]
        public void should_copy_as_custom_not_route()
        {
            var source = _service.CreateCustom(_franchise.Id, "Source", true, Items(Tv, "2", "1"));

            var copy = _service.CopyAsCustom(source.Id, "Copy");

            copy.Id.Should().NotBe(source.Id);
            copy.Kind.Should().Be(WatchOrderKind.Custom);
            copy.IsRoute.Should().BeFalse();
            Keys(_service.Get(copy.Id)).Should().Equal($"{Tv}:2", $"{Tv}:1");
        }

        [Test]
        public void should_reject_item_without_episode_number()
        {
            Action create = () => _service.CreateCustom(_franchise.Id, "Bad", false, new List<WatchOrderItem> { new WatchOrderItem { AniDbId = Tv } });

            create.Should().Throw<BadRequestException>();
        }

        [Test]
        public void should_reject_custom_items_outside_the_franchise_without_storing_the_order()
        {
            Action create = () => _service.CreateCustom(_franchise.Id, "Bad", false, Items(55555, "1"));

            create.Should().Throw<BadRequestException>();
            _service.GetForFranchise(_franchise.Id).Should().BeEmpty();
        }

        [Test]
        public void should_reject_updating_a_custom_order_with_items_outside_the_franchise()
        {
            var order = _service.CreateCustom(_franchise.Id, "Mine", false, Items(Tv, "1"));

            Action update = () => _service.UpdateCustom(order, Items(55555, "1"));

            update.Should().Throw<BadRequestException>();
            Keys(_service.Get(order.Id)).Should().Equal($"{Tv}:1");
        }

        [Test]
        public void should_allow_copying_an_order_with_entries_that_are_not_in_the_library()
        {
            _community = new List<CommunityWatchOrder> { Community("route", true, false, new[] { Tv }, (Tv, "1"), (11111, "1")) };
            _service.SyncCommunityOrders(_franchise.Id);
            var source = _service.GetForFranchise(_franchise.Id).Single(o => o.Kind == WatchOrderKind.Community);

            var copy = _service.CopyAsCustom(source.Id, "Copy");

            Keys(_service.Get(copy.Id)).Should().Equal($"{Tv}:1", "11111:1");
        }

        [Test]
        public void should_clear_franchise_default_when_default_order_is_deleted()
        {
            var order = _service.CreateCustom(_franchise.Id, "Mine", false, Items(Tv, "1"));
            _franchise.DefaultWatchOrderId = order.Id;
            _franchises.Update(_franchise);

            _service.Delete(order.Id);

            _franchises.Get(_franchise.Id).DefaultWatchOrderId.Should().BeNull();
            Db.All<WatchOrderItem>().Should().BeEmpty();
        }

        [Test]
        public void should_move_non_release_orders_on_merge_and_drop_the_merged_release_order()
        {
            _service.RecomputeReleaseOrder(_franchise.Id);
            Mocker.GetMock<ISeriesService>().Setup(s => s.FindByFranchiseId(_other.Id)).Returns(new List<Series> { new Series { Id = 3, AniDbId = 1, FranchiseId = _other.Id } });
            var custom = _service.CreateCustom(_other.Id, "Route", true, Items(1, "1"));
            Subject.Insert(new WatchOrder { FranchiseId = _other.Id, Name = "Old release", Kind = WatchOrderKind.Release, UpdatedAt = DateTime.UtcNow });

            var moved = _service.MoveToFranchise(_other.Id, _franchise.Id);

            moved.Should().Equal(custom.Id);

            var orders = _service.GetForFranchise(_franchise.Id);

            orders.Select(o => o.Kind).Should().BeEquivalentTo(new[] { WatchOrderKind.Release, WatchOrderKind.Custom });
            orders.Single(o => o.Kind == WatchOrderKind.Release).Items.Should().HaveCount(29);
            _service.GetForFranchise(_other.Id).Should().BeEmpty();
        }

        [Test]
        public void should_not_duplicate_a_community_order_the_kept_franchise_already_has_on_merge()
        {
            Subject.Insert(new WatchOrder { FranchiseId = _franchise.Id, Name = "C", Kind = WatchOrderKind.Community, SourceRef = "same", UpdatedAt = DateTime.UtcNow });
            Subject.Insert(new WatchOrder { FranchiseId = _other.Id, Name = "C", Kind = WatchOrderKind.Community, SourceRef = "same", UpdatedAt = DateTime.UtcNow });
            _community.Add(Community("same", false, false, new[] { Tv }, (Tv, "1")));
            Mocker.GetMock<ISeriesService>().Setup(s => s.FindByFranchiseId(_other.Id)).Returns(new List<Series>());

            var moved = _service.MoveToFranchise(_other.Id, _franchise.Id);

            moved.Should().BeEmpty();
            _service.GetForFranchise(_franchise.Id).Should().ContainSingle(o => o.Kind == WatchOrderKind.Community);
        }

        [Test]
        public void should_not_rewrite_release_order_when_nothing_moved()
        {
            _service.RecomputeReleaseOrder(_franchise.Id);
            var first = _service.GetForFranchise(_franchise.Id).Single();
            first.UpdatedAt = new DateTime(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            Subject.Update(first);
            var itemIds = Db.All<WatchOrderItem>().Select(i => i.Id).ToList();

            _service.RecomputeReleaseOrder(_franchise.Id);

            Subject.Get(first.Id).UpdatedAt.Should().Be(first.UpdatedAt);
            Db.All<WatchOrderItem>().Select(i => i.Id).Should().Equal(itemIds);

            _episodes.RemoveAll(e => e.SeriesId == 2 && e.EpisodeNumber > 1);
            _service.RecomputeReleaseOrder(_franchise.Id);

            Subject.Get(first.Id).UpdatedAt.Should().BeAfter(first.UpdatedAt);
            Db.All<WatchOrderItem>().Should().HaveCount(17);
        }

        [Test]
        public void should_point_kept_default_at_counterpart_when_merged_default_is_a_dropped_duplicate()
        {
            var kept = Subject.Insert(new WatchOrder { FranchiseId = _franchise.Id, Name = "C", Kind = WatchOrderKind.Community, SourceRef = "same", UpdatedAt = DateTime.UtcNow });
            var dropped = Subject.Insert(new WatchOrder { FranchiseId = _other.Id, Name = "C", Kind = WatchOrderKind.Community, SourceRef = "same", UpdatedAt = DateTime.UtcNow });
            _community.Add(Community("same", false, false, new[] { Tv }, (Tv, "1")));
            _other.DefaultWatchOrderId = dropped.Id;
            _franchises.Update(_other);
            Mocker.GetMock<ISeriesService>().Setup(s => s.FindByFranchiseId(_other.Id)).Returns(new List<Series>());

            _service.MoveToFranchise(_other.Id, _franchise.Id);

            _franchises.Get(_franchise.Id).DefaultWatchOrderId.Should().Be(kept.Id);
        }

        [Test]
        public void should_sync_community_orders_for_matching_franchises()
        {
            _community.Add(Community("attack-on-titan-true-route", true, true, new[] { Tv, Sequel }, (Tv, "1"), (Tv, "S1"), (Sequel, "1")));
            _community.Add(Community("unrelated", false, false, new[] { 999 }, (999, "1")));
            Mocker.GetMock<ISeriesService>().Setup(s => s.FindByFranchiseId(_other.Id)).Returns(new List<Series>());

            _service.SyncCommunityOrders();

            var order = _service.GetForFranchise(_franchise.Id).Single();

            order.Kind.Should().Be(WatchOrderKind.Community);
            order.SourceRef.Should().Be("attack-on-titan-true-route");
            order.IsRoute.Should().BeTrue();
            order.Name.Should().Be("attack-on-titan-true-route");
            Keys(order).Should().Equal($"{Tv}:1", $"{Tv}:S1", $"{Sequel}:1");
            _service.GetForFranchise(_other.Id).Should().BeEmpty();

            // Idempotent, and picks up edits in place
            var itemIds = Db.All<WatchOrderItem>().Select(i => i.Id).ToList();
            _service.SyncCommunityOrders();
            Db.All<WatchOrderItem>().Select(i => i.Id).Should().Equal(itemIds);

            // Nothing changed: the row is not touched
            var stamp = new DateTime(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            order.UpdatedAt = stamp;
            Subject.Update(order);
            _service.SyncCommunityOrders();
            Subject.Get(order.Id).UpdatedAt.Should().Be(stamp);

            _community[0] = Community("attack-on-titan-true-route", false, true, new[] { Tv }, (Tv, "2"));
            _service.SyncCommunityOrders();

            var updated = _service.GetForFranchise(_franchise.Id).Single();

            updated.Id.Should().Be(order.Id);
            updated.IsRoute.Should().BeFalse();
            Keys(updated).Should().Equal($"{Tv}:2");
        }

        [Test]
        public void should_delete_vanished_community_orders()
        {
            _community.Add(Community("gone", false, false, new[] { Tv }, (Tv, "1")));
            _service.SyncCommunityOrders(_franchise.Id);
            var order = _service.GetForFranchise(_franchise.Id).Single();
            _franchise.DefaultWatchOrderId = order.Id;
            _franchises.Update(_franchise);

            _community.Clear();
            _service.SyncCommunityOrders(_franchise.Id);

            _service.GetForFranchise(_franchise.Id).Should().BeEmpty();
            Db.All<WatchOrderItem>().Should().BeEmpty();
            _franchises.Get(_franchise.Id).DefaultWatchOrderId.Should().BeNull();
        }

        [Test]
        public void should_default_to_community_order_flagged_is_default_even_when_a_route()
        {
            _community.Add(Community("plain", false, false, new[] { Tv }, (Tv, "1")));
            _community.Add(Community("route", true, true, new[] { Tv }, (Tv, "2")));
            _service.RecomputeReleaseOrder(_franchise.Id);
            _service.SyncCommunityOrders(_franchise.Id);

            _service.GetDefault(_franchise.Id).SourceRef.Should().Be("route");

            _community[1].IsDefault = false;
            _service.SyncCommunityOrders(_franchise.Id);

            _service.GetDefault(_franchise.Id).SourceRef.Should().Be("plain");
        }

        [Test]
        public void should_sync_community_orders_when_an_entry_is_refreshed()
        {
            _community.Add(Community("c", false, false, new[] { Tv }, (Tv, "1")));

            _service.Handle(new EpisodeInfoRefreshedEvent(_entries[0], new List<Episode>(), new List<Episode>(), new List<Episode>()));

            _service.GetForFranchise(_franchise.Id).Should().Contain(o => o.Kind == WatchOrderKind.Community && o.SourceRef == "c");
        }

        [Test]
        public void should_sync_community_orders_when_franchises_merge()
        {
            _community.Add(Community("c", false, false, new[] { Tv }, (Tv, "1")));
            Mocker.GetMock<ISeriesService>().Setup(s => s.FindByFranchiseId(_other.Id)).Returns(new List<Series>());

            _service.MoveToFranchise(_other.Id, _franchise.Id);

            _service.GetForFranchise(_franchise.Id).Should().Contain(o => o.Kind == WatchOrderKind.Community && o.SourceRef == "c");
        }

        [Test]
        public void should_keep_community_orders_and_default_when_community_data_is_unavailable()
        {
            _community.Add(Community("plain", false, false, new[] { Tv }, (Tv, "1")));
            _community.Add(Community("route", true, true, new[] { Tv }, (Tv, "2")));
            _service.RecomputeReleaseOrder(_franchise.Id);
            _service.SyncCommunityOrders(_franchise.Id);
            var plain = _service.GetForFranchise(_franchise.Id).Single(o => o.SourceRef == "plain");

            // URL set but nothing loadable (first run offline, or stored copy invalid)
            _community = null;
            _service.SyncCommunityOrders();

            _service.GetForFranchise(_franchise.Id).Where(o => o.Kind == WatchOrderKind.Community).Select(o => o.SourceRef).Should().BeEquivalentTo("plain", "route");
            _service.GetDefault(_franchise.Id).SourceRef.Should().Be("route");

            _franchise.DefaultWatchOrderId = plain.Id;
            _franchises.Update(_franchise);
            _service.SyncCommunityOrders();

            _franchises.Get(_franchise.Id).DefaultWatchOrderId.Should().Be(plain.Id);
            _service.GetDefault(_franchise.Id).Id.Should().Be(plain.Id);
        }

        [Test]
        public void should_sync_one_community_order_into_every_matching_franchise()
        {
            _community.Add(Community("shared", false, false, new[] { Tv, Sequel }, (Tv, "1"), (Sequel, "1")));
            Mocker.GetMock<ISeriesService>().Setup(s => s.FindByFranchiseId(_other.Id)).Returns(new List<Series> { new Series { Id = 3, AniDbId = Sequel, FranchiseId = _other.Id } });

            _service.SyncCommunityOrders();

            var first = _service.GetForFranchise(_franchise.Id).Single();
            var second = _service.GetForFranchise(_other.Id).Single();

            first.Id.Should().NotBe(second.Id);
            first.SourceRef.Should().Be("shared");
            second.SourceRef.Should().Be("shared");
            Keys(second).Should().Equal($"{Tv}:1", $"{Sequel}:1");
            Db.All<WatchOrderItem>().Should().HaveCount(4);
        }

        [Test]
        public void should_ignore_surrounding_whitespace_in_community_episode_numbers()
        {
            _community.Add(Community("c", false, false, new[] { Tv }, (Tv, " 1 ")));
            _service.SyncCommunityOrders(_franchise.Id);
            var order = _service.GetForFranchise(_franchise.Id).Single();
            order.UpdatedAt = new DateTime(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            Subject.Update(order);

            _service.SyncCommunityOrders(_franchise.Id);

            Subject.Get(order.Id).UpdatedAt.Should().Be(order.UpdatedAt);
        }

        private TmdbEpisodeGroup GivenGroup()
        {
            var group = JsonSerializer.Deserialize<TmdbEpisodeGroup>(ReadAllText("Files/Tmdb/episode_group.json"), STJson.GetSerializerSettings());

            Mocker.GetMock<ITmdbClient>().Setup(t => t.GetEpisodeGroup(group.Id)).Returns(() => group);

            return group;
        }

        [Test]
        public void should_list_groups_for_every_distinct_tmdb_tv_id()
        {
            var list = JsonSerializer.Deserialize<TmdbEpisodeGroupList>(ReadAllText("Files/Tmdb/episode_groups.json"), STJson.GetSerializerSettings());
            _entries.Add(new Series { Id = 3, AniDbId = 3, FranchiseId = _franchise.Id, TmdbId = 77 });
            _entries.Add(new Series { Id = 4, AniDbId = 4, FranchiseId = _franchise.Id, TmdbId = 0 });
            Mocker.GetMock<ITmdbClient>().Setup(t => t.GetEpisodeGroups(1429)).Returns(list.Results);
            Mocker.GetMock<ITmdbClient>().Setup(t => t.GetEpisodeGroups(77)).Returns(new List<TmdbEpisodeGroupSummary>());

            _service.ListTmdbGroups(_franchise.Id).Select(g => g.Name).Should().Equal("Story order", "Original air date");

            Mocker.GetMock<ITmdbClient>().Verify(t => t.GetEpisodeGroups(1429), Times.Once());
            Mocker.GetMock<ITmdbClient>().Verify(t => t.GetEpisodeGroups(77), Times.Once());
            Mocker.GetMock<ITmdbClient>().VerifyNoOtherCalls();
        }

        [Test]
        public void should_import_group_in_group_then_episode_order()
        {
            var group = GivenGroup();

            var result = _service.ImportTmdbGroup(_franchise.Id, group.Id);

            result.Order.Kind.Should().Be(WatchOrderKind.Tmdb);
            result.Order.SourceRef.Should().Be(group.Id);
            result.Order.Name.Should().Be("Story order");
            Keys(_service.Get(result.Order.Id)).Should().Equal($"{Tv}:1", $"{Tv}:2", $"{Sequel}:1", $"{Sequel}:2");
        }

        [Test]
        public void should_report_unmapped_count()
        {
            var result = _service.ImportTmdbGroup(_franchise.Id, GivenGroup().Id);

            result.UnmappedCount.Should().Be(1);
        }

        [Test]
        public void should_replace_items_on_reimport()
        {
            var group = GivenGroup();
            var first = _service.ImportTmdbGroup(_franchise.Id, group.Id);

            group.Groups.RemoveAll(g => g.Order == 2);
            var second = _service.ImportTmdbGroup(_franchise.Id, group.Id);

            second.Order.Id.Should().Be(first.Order.Id);
            second.UnmappedCount.Should().Be(0);
            _service.GetForFranchise(_franchise.Id).Should().ContainSingle(o => o.Kind == WatchOrderKind.Tmdb);
            Keys(_service.Get(first.Order.Id)).Should().Equal($"{Tv}:1", $"{Tv}:2");
            Db.All<WatchOrderItem>().Should().HaveCount(2);
        }

        [Test]
        public void should_keep_default_pointing_at_the_order_across_reimport()
        {
            var group = GivenGroup();
            var first = _service.ImportTmdbGroup(_franchise.Id, group.Id);
            _franchise.DefaultWatchOrderId = first.Order.Id;
            _franchises.Update(_franchise);

            _service.ImportTmdbGroup(_franchise.Id, group.Id);

            _franchises.Get(_franchise.Id).DefaultWatchOrderId.Should().Be(first.Order.Id);
        }

        [Test]
        public void should_key_lookup_by_tmdb_show_id()
        {
            _entries[0].TmdbId = 1;
            _entries[1].TmdbId = 2;
            _episodes.Clear();
            _episodes.Add(new Episode { Id = 1, SeriesId = 1, EpisodeNumber = 1, AniDbEpisodeNumber = "1", TmdbSeasonNumber = 1, TmdbEpisodeNumber = 1 });
            _episodes.Add(new Episode { Id = 2, SeriesId = 2, EpisodeNumber = 1, AniDbEpisodeNumber = "1", TmdbSeasonNumber = 1, TmdbEpisodeNumber = 1 });

            var group = new TmdbEpisodeGroup
            {
                Id = "g",
                Name = "G",
                Groups = new List<TmdbEpisodeGroupEntry>
                {
                    new TmdbEpisodeGroupEntry
                    {
                        Order = 1,
                        Episodes = new List<TmdbGroupEpisode>
                        {
                            new TmdbGroupEpisode { ShowId = 1, SeasonNumber = 1, EpisodeNumber = 1, Order = 0 },
                            new TmdbGroupEpisode { ShowId = 3, SeasonNumber = 1, EpisodeNumber = 1, Order = 1 }
                        }
                    }
                }
            };
            Mocker.GetMock<ITmdbClient>().Setup(t => t.GetEpisodeGroup("g")).Returns(group);

            var result = _service.ImportTmdbGroup(_franchise.Id, "g");

            Keys(_service.Get(result.Order.Id)).Should().Equal($"{Tv}:1");
            result.UnmappedCount.Should().Be(1);
        }

        [Test]
        public void should_prefer_earliest_entry_when_split_cours_share_a_tmdb_episode()
        {
            // Entry 2 aired later but is listed first
            _episodes.Clear();
            _episodes.Add(new Episode { Id = 1, SeriesId = 2, EpisodeNumber = 1, AniDbEpisodeNumber = "1", TmdbSeasonNumber = 1, TmdbEpisodeNumber = 1 });
            _episodes.Add(new Episode { Id = 2, SeriesId = 1, EpisodeNumber = 1, AniDbEpisodeNumber = "1", TmdbSeasonNumber = 1, TmdbEpisodeNumber = 1 });

            var group = new TmdbEpisodeGroup
            {
                Id = "g",
                Name = "G",
                Groups = new List<TmdbEpisodeGroupEntry>
                {
                    new TmdbEpisodeGroupEntry { Order = 1, Episodes = new List<TmdbGroupEpisode> { new TmdbGroupEpisode { ShowId = 1429, SeasonNumber = 1, EpisodeNumber = 1 } } }
                }
            };
            Mocker.GetMock<ITmdbClient>().Setup(t => t.GetEpisodeGroup("g")).Returns(group);

            Keys(_service.Get(_service.ImportTmdbGroup(_franchise.Id, "g").Order.Id)).Should().Equal($"{Tv}:1");
        }

        [Test]
        public void should_throw_when_tmdb_not_configured()
        {
            Mocker.GetMock<ITmdbClient>().Setup(t => t.GetEpisodeGroups(It.IsAny<int>())).Throws(new TmdbNotConfiguredException());
            Mocker.GetMock<ITmdbClient>().Setup(t => t.GetEpisodeGroup(It.IsAny<string>())).Throws(new TmdbNotConfiguredException());

            Action list = () => _service.ListTmdbGroups(_franchise.Id);
            Action import = () => _service.ImportTmdbGroup(_franchise.Id, "x");

            list.Should().Throw<TmdbNotConfiguredException>();
            import.Should().Throw<TmdbNotConfiguredException>();
            _service.GetForFranchise(_franchise.Id).Should().BeEmpty();
        }
    }
}
