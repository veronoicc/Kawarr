using System;
using System.Collections.Generic;
using System.Linq;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.Configuration.Events;
using NzbDrone.Core.Franchises;
using NzbDrone.Core.Franchises.Events;
using NzbDrone.Core.Messaging.Events;
using NzbDrone.Core.MetadataSource.AniDb;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Core.Tv;
using NzbDrone.Core.WatchOrders;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.Franchises
{
    [TestFixture]
    public class FranchiseServiceFixture : CoreTest<FranchiseService>
    {
        private readonly Dictionary<int, string> _xml = new Dictionary<int, string>();
        private readonly List<int> _fetched = new List<int>();
        private readonly List<Franchise> _franchises = new List<Franchise>();
        private readonly Dictionary<int, Series> _library = new Dictionary<int, Series>();

        [SetUp]
        public void Setup()
        {
            _xml.Clear();
            _fetched.Clear();
            _franchises.Clear();
            _library.Clear();

            Mocker.GetMock<IWatchOrderService>()
                  .Setup(w => w.MoveToFranchise(It.IsAny<int>(), It.IsAny<int>()))
                  .Returns(new List<int>());

            Mocker.GetMock<IAniDbCacheRepository>()
                  .Setup(c => c.FindByAniDbId(It.IsAny<int>()))
                  .Returns((AniDbCache)null);

            Mocker.GetMock<IAniDbHttpClient>()
                  .Setup(c => c.GetAnimeXml(It.IsAny<int>()))
                  .Returns<int>(aid =>
                  {
                      _fetched.Add(aid);
                      return _xml.TryGetValue(aid, out var xml) ? xml : throw new Exception($"Unexpected fetch of aid {aid}");
                  });

            Mocker.GetMock<IFranchiseRepository>()
                  .Setup(r => r.All())
                  .Returns(() => _franchises.ToList());

            Mocker.GetMock<IFranchiseRepository>()
                  .Setup(r => r.Get(It.IsAny<int>()))
                  .Returns<int>(id => _franchises.Single(f => f.Id == id));

            Mocker.GetMock<IFranchiseRepository>()
                  .Setup(r => r.Insert(It.IsAny<Franchise>()))
                  .Returns<Franchise>(f =>
                  {
                      f.Id = _franchises.Select(x => x.Id).DefaultIfEmpty(0).Max() + 1;
                      _franchises.Add(f);
                      return f;
                  });

            Mocker.GetMock<IFranchiseRepository>()
                  .Setup(r => r.Delete(It.IsAny<int>()))
                  .Callback<int>(id => _franchises.RemoveAll(f => f.Id == id));

            Mocker.GetMock<ISeriesService>()
                  .Setup(s => s.FindByAniDbId(It.IsAny<int>()))
                  .Returns<int>(aid => _library.TryGetValue(aid, out var s) ? s : null);

            Mocker.GetMock<ISeriesService>()
                  .Setup(s => s.FindByFranchiseId(It.IsAny<int>()))
                  .Returns<int>(id => _library.Values.Where(s => s.FranchiseId == id).ToList());

            Mocker.GetMock<ISeriesService>()
                  .Setup(s => s.UpdateSeries(It.IsAny<Series>(), It.IsAny<bool>(), It.IsAny<bool>()))
                  .Returns<Series, bool, bool>((s, _, _) => s);
        }

        private static string Node(int aid, string type, string start, string title, params (int Aid, string Type)[] related)
        {
            var relations = string.Concat(related.Select(r => $"<anime id=\"{r.Aid}\" type=\"{r.Type}\">Related {r.Aid}</anime>"));

            return $"<anime id=\"{aid}\" restricted=\"false\"><type>{type}</type><startdate>{start}</startdate>" +
                   $"<titles><title xml:lang=\"x-jat\" type=\"main\">{title}</title></titles>" +
                   $"<relatedanime>{relations}</relatedanime></anime>";
        }

        private void GivenRealFixture(int aid)
        {
            _xml[aid] = ReadAllText($"Files/AniDb/{aid}.xml");
        }

        private static readonly int[] SnkMembers = { 9541, 10944, 9826, 10583, 15582, 13241, 13546 };

        // The recorded 9541/10944 XML relate to entries that have no recording: stub them so the BFS has something to fetch.
        private void GivenSnkRelatives()
        {
            _xml[9826] = Node(9826, "OVA", "2013-12-09", "Shingeki no Kyojin OAD");
            _xml[10583] = Node(10583, "Movie", "2014-11-22", "Gekijouban Shingeki no Kyojin");
            _xml[15582] = Node(15582, "Movie", "2020-09-12", "Shingeki no Kyojin: Chronicle");
            _xml[13241] = Node(13241, "TV Series", "2018-07-23", "Shingeki no Kyojin Season 3");
            _xml[13546] = Node(13546, "Movie", "2018-01-06", "Gekijouban Shingeki no Kyojin Season 2: Kakusei no Houkou");
        }

        private void GivenSnk()
        {
            GivenRealFixture(9541);
            GivenRealFixture(10944);
            GivenSnkRelatives();
        }

        private Series GivenLibrarySeries(int aid, int franchiseId = 0, int id = 0)
        {
            var series = new Series { Id = id == 0 ? aid : id, AniDbId = aid, FranchiseId = franchiseId };
            _library[aid] = series;
            return series;
        }

        [Test]
        public void should_group_sequel_chain_into_one_franchise()
        {
            GivenSnk();
            var series = GivenLibrarySeries(9541);

            var franchise = Subject.GetOrCreateForSeries(series);

            franchise.RootAniDbId.Should().Be(9541);
            franchise.Title.Should().Be("Shingeki no Kyojin");
            series.FranchiseId.Should().Be(franchise.Id);
            _franchises.Should().ContainSingle();
            _fetched.Distinct().Should().BeEquivalentTo(SnkMembers);
        }

        [Test]
        public void should_persist_relations_of_visited_entries()
        {
            GivenSnk();

            Subject.GetOrCreateForSeries(GivenLibrarySeries(9541));

            Mocker.GetMock<IAnimeRelationRepository>()
                  .Verify(r => r.ReplaceFor(9541, It.Is<List<AnimeRelation>>(l => l.Count == 5 && l.Any(x => x.RelatedAniDbId == 10944 && x.RelationType == AnimeRelationType.Sequel))), Times.Once());
        }

        [Test]
        public void should_not_merge_same_setting_relations()
        {
            GivenSnk();

            // The recording only has an 'Alternative Setting'; make it 'Same Setting' and add an 'Other' relation, neither may be followed.
            _xml[9541] = _xml[9541]
                .Replace("type=\"Alternative Setting\"", "type=\"Same Setting\"")
                .Replace("</relatedanime>", "<anime id=\"8693\" type=\"Other\">Nexus</anime></relatedanime>");

            _franchises.Add(new Franchise { Id = 5, RootAniDbId = 11468, Title = "Shingeki! Kyojin Chuugakkou" });
            var other = GivenLibrarySeries(11468, 5);

            var series = GivenLibrarySeries(9541);

            var franchise = Subject.GetOrCreateForSeries(series);

            franchise.Id.Should().NotBe(5);
            _fetched.Should().NotContain(11468);
            _fetched.Should().NotContain(8693);
            other.FranchiseId.Should().Be(5);
            _franchises.Should().Contain(f => f.Id == 5);
            Mocker.GetMock<ISeriesService>().Verify(s => s.UpdateSeries(other, It.IsAny<bool>(), It.IsAny<bool>()), Times.Never());
        }

        [Test]
        public void should_merge_two_franchises_when_bfs_meets()
        {
            GivenSnk();

            _franchises.Add(new Franchise { Id = 1, RootAniDbId = 9541, Title = "Attack on Titan" });
            _franchises.Add(new Franchise { Id = 2, RootAniDbId = 10944, Title = "Attack on Titan Season 2" });
            var first = GivenLibrarySeries(9541, 1);
            var second = GivenLibrarySeries(10944, 2);

            var franchise = Subject.GetOrCreateForSeries(first);

            franchise.Id.Should().Be(1);
            second.FranchiseId.Should().Be(1);
            _franchises.Should().ContainSingle(f => f.Id == 1);
            Mocker.GetMock<ISeriesService>().Verify(s => s.SetFranchiseId(second), Times.Once());
        }

        [Test]
        public void should_carry_the_folder_over_when_merging_into_a_franchise_without_one()
        {
            GivenSnk();

            _franchises.Add(new Franchise { Id = 1, RootAniDbId = 9541, Title = "Attack on Titan" });
            _franchises.Add(new Franchise { Id = 2, RootAniDbId = 10944, Title = "Attack on Titan Season 2", Path = "/media/Attack on Titan Season 2" });
            var first = GivenLibrarySeries(9541, 1);
            GivenLibrarySeries(10944, 2);

            Subject.GetOrCreateForSeries(first).Path.Should().Be("/media/Attack on Titan Season 2");
        }

        [Test]
        public void should_move_watch_orders_and_adopt_the_merged_default_order_when_merging()
        {
            GivenSnk();

            _franchises.Add(new Franchise { Id = 1, RootAniDbId = 9541, Title = "Attack on Titan" });
            _franchises.Add(new Franchise { Id = 2, RootAniDbId = 10944, Title = "Attack on Titan Season 2", DefaultWatchOrderId = 42 });
            var first = GivenLibrarySeries(9541, 1);
            GivenLibrarySeries(10944, 2);

            Mocker.GetMock<IWatchOrderService>().Setup(w => w.MoveToFranchise(2, 1)).Returns(new List<int> { 42 });

            Subject.GetOrCreateForSeries(first).DefaultWatchOrderId.Should().Be(42);

            Mocker.GetMock<IWatchOrderService>().Verify(w => w.MoveToFranchise(2, 1), Times.Once());
        }

        [Test]
        public void should_keep_the_default_order_of_the_kept_franchise_when_merging()
        {
            GivenSnk();

            _franchises.Add(new Franchise { Id = 1, RootAniDbId = 9541, Title = "Attack on Titan", DefaultWatchOrderId = 7 });
            _franchises.Add(new Franchise { Id = 2, RootAniDbId = 10944, Title = "Attack on Titan Season 2", DefaultWatchOrderId = 42 });
            var first = GivenLibrarySeries(9541, 1);
            GivenLibrarySeries(10944, 2);

            Mocker.GetMock<IWatchOrderService>().Setup(w => w.MoveToFranchise(2, 1)).Returns(new List<int> { 42 });

            Subject.GetOrCreateForSeries(first).DefaultWatchOrderId.Should().Be(7);
        }

        [Test]
        public void should_reuse_franchise_of_not_yet_inserted_member_via_root()
        {
            GivenSnk();

            var first = new Series { AniDbId = 9541 };
            var second = new Series { AniDbId = 10944 };

            var a = Subject.GetOrCreateForSeries(first);
            var b = Subject.GetOrCreateForSeries(second);

            b.Id.Should().Be(a.Id);
            _franchises.Should().ContainSingle();
        }

        [Test]
        public void should_repoint_entry_with_stale_franchise_id_to_the_surviving_franchise_on_recompute()
        {
            GivenSnk();

            _franchises.Add(new Franchise { Id = 1, RootAniDbId = 9541, Title = "Attack on Titan" });
            GivenLibrarySeries(9541, 1);
            var stale = GivenLibrarySeries(10944, 2);

            Subject.Recompute(2);

            stale.FranchiseId.Should().Be(1);
            Mocker.GetMock<ISeriesService>().Verify(s => s.SetFranchiseId(stale), Times.Once());
            _franchises.Should().ContainSingle(f => f.Id == 1);
        }

        [Test]
        public void should_create_a_franchise_for_entries_whose_franchise_no_longer_exists()
        {
            GivenSnk();

            var stale = GivenLibrarySeries(9541, 99);

            Subject.Recompute(99);

            _franchises.Should().ContainSingle();
            stale.FranchiseId.Should().Be(_franchises.Single().Id);
        }

        [Test]
        public void should_refresh_watch_orders_of_the_surviving_franchise_after_repointing_entries()
        {
            GivenSnk();

            _franchises.Add(new Franchise { Id = 1, RootAniDbId = 9541, Title = "Attack on Titan" });
            GivenLibrarySeries(9541, 1);
            GivenLibrarySeries(10944, 2);

            Subject.Recompute(2);

            Mocker.GetMock<IWatchOrderService>().Verify(w => w.RecomputeReleaseOrder(1), Times.Once());
            Mocker.GetMock<IWatchOrderService>().Verify(w => w.SyncCommunityOrders(1), Times.Once());
        }

        [Test]
        public void should_apply_monitor_new_entries_from_add_options_to_a_new_franchise()
        {
            GivenSnk();

            var first = new Series { AniDbId = 9541, AddOptions = new AddSeriesOptions { MonitorNewEntries = MonitorNewEntriesType.MainStory } };

            Subject.GetOrCreateForSeries(first).MonitorNewEntries.Should().Be(MonitorNewEntriesType.MainStory);
        }

        [Test]
        public void should_not_change_policy_of_existing_franchise_on_a_later_add()
        {
            GivenSnk();

            Subject.GetOrCreateForSeries(new Series { AniDbId = 9541, AddOptions = new AddSeriesOptions { MonitorNewEntries = MonitorNewEntriesType.MainStory } });

            var later = Subject.GetOrCreateForSeries(new Series { AniDbId = 10944, AddOptions = new AddSeriesOptions { MonitorNewEntries = MonitorNewEntriesType.Everything } });

            later.MonitorNewEntries.Should().Be(MonitorNewEntriesType.MainStory);
            _franchises.Should().ContainSingle().Which.MonitorNewEntries.Should().Be(MonitorNewEntriesType.MainStory);
        }

        [Test]
        public void should_stop_at_60_entries()
        {
            for (var aid = 1; aid <= 100; aid++)
            {
                var related = new List<(int, string)>();

                if (aid > 1)
                {
                    related.Add((aid - 1, "Prequel"));
                }

                if (aid < 100)
                {
                    related.Add((aid + 1, "Sequel"));
                }

                _xml[aid] = Node(aid, "TV Series", $"2000-01-{(aid % 28) + 1:00}", $"Entry {aid}", related.ToArray());
            }

            var members = Subject.GetMemberAniDbIds(1);

            members.Should().HaveCount(60);
            _fetched.Distinct().Should().HaveCount(60);
        }

        [Test]
        public void should_title_franchise_after_earliest_series_entry_not_movie()
        {
            _xml[1] = Node(1, "Movie", "1999-01-01", "Early Movie", (2, "Side Story"));
            _xml[2] = Node(2, "TV Series", "2001-01-01", "The Series", (1, "Parent Story"), (3, "Sequel"));
            _xml[3] = Node(3, "TV Series", "2002-01-01", "The Series 2", (2, "Prequel"));

            var franchise = Subject.GetOrCreateForSeries(GivenLibrarySeries(3));

            franchise.RootAniDbId.Should().Be(2);
            franchise.Title.Should().Be("The Series");
        }

        [Test]
        public void should_fall_back_to_earliest_entry_when_no_series_format()
        {
            _xml[1] = Node(1, "Movie", "1999-01-01", "Early Movie", (2, "Side Story"));
            _xml[2] = Node(2, "Movie", "2001-01-01", "Later Movie", (1, "Parent Story"));

            var franchise = Subject.GetOrCreateForSeries(GivenLibrarySeries(2));

            franchise.RootAniDbId.Should().Be(1);
        }

        [Test]
        public void should_read_cached_xml_before_fetching()
        {
            _xml[2] = Node(2, "TV Series", "2001-01-01", "Cached");

            Mocker.GetMock<IAniDbCacheRepository>()
                  .Setup(c => c.FindByAniDbId(2))
                  .Returns(AniDbCache.Create(2, _xml[2], DateTime.UtcNow.AddDays(-30)));

            var franchise = Subject.GetOrCreateForSeries(GivenLibrarySeries(2));

            franchise.Title.Should().Be("Cached");
            _fetched.Should().BeEmpty();
        }

        private static string Chained(int aid, string type, string start, int episodes, params (int Aid, string Type)[] related)
        {
            return Node(aid, type, start, $"Entry {aid}", related).Replace("</type>", $"</type><episodecount>{episodes}</episodecount>");
        }

        [Test]
        public void should_return_main_story_chain_in_start_order()
        {
            _xml[1] = Chained(1, "TV Series", "2001-01-01", 12, (2, "Sequel"), (3, "Sequel"));
            _xml[2] = Chained(2, "TV Series", "2002-01-01", 12, (1, "Prequel"));
            _xml[3] = Chained(3, "Movie", "2001-06-01", 1, (1, "Prequel"));
            GivenLibrarySeries(1, 7);
            GivenLibrarySeries(2, 7);
            GivenLibrarySeries(3, 7);

            Subject.GetMainStoryChain(7).Select(e => (e.AniDbId, e.SeriesId, e.AbsoluteOffset)).Should().Equal((1, 1, 0), (2, 2, 12));
        }

        [Test]
        public void should_build_cached_chain_without_fetching_or_writing()
        {
            _xml[1] = Chained(1, "TV Series", "2001-01-01", 12, (2, "Sequel"));
            _xml[2] = Chained(2, "TV Series", "2002-01-01", 12, (1, "Prequel"));
            GivenLibrarySeries(1, 7);
            GivenLibrarySeries(2, 7);
            Mocker.GetMock<IAniDbCacheRepository>()
                  .Setup(c => c.FindByAniDbId(1))
                  .Returns(AniDbCache.Create(1, _xml[1], DateTime.UtcNow.AddDays(-30)));
            Mocker.GetMock<IAniDbCacheRepository>()
                  .Setup(c => c.FindByAniDbId(2))
                  .Returns(AniDbCache.Create(2, _xml[2], DateTime.UtcNow.AddDays(-30)));

            var chain = Subject.GetCachedMainStoryChain(7);

            chain.Select(e => (e.AniDbId, e.SeriesId, e.AbsoluteOffset)).Should().Equal((1, 1, 0), (2, 2, 12));
            _fetched.Should().BeEmpty();
            Mocker.GetMock<IAnimeRelationRepository>().Verify(r => r.ReplaceFor(It.IsAny<int>(), It.IsAny<List<AnimeRelation>>()), Times.Never());
        }

        [Test]
        public void should_return_no_cached_chain_when_a_member_is_uncached_instead_of_fetching()
        {
            _xml[1] = Chained(1, "TV Series", "2001-01-01", 12, (2, "Sequel"));
            _xml[2] = Chained(2, "TV Series", "2002-01-01", 12, (1, "Prequel"));
            GivenLibrarySeries(1, 7);
            Mocker.GetMock<IAniDbCacheRepository>()
                  .Setup(c => c.FindByAniDbId(1))
                  .Returns(AniDbCache.Create(1, _xml[1], DateTime.UtcNow.AddDays(-30)));

            var chain = Subject.GetCachedMainStoryChain(7);

            chain.Should().BeNull();
            _fetched.Should().BeEmpty();
        }

        [Test]
        public void should_ignore_uncached_non_sequel_relatives_in_the_cached_chain()
        {
            _xml[1] = Chained(1, "TV Series", "2001-01-01", 12, (2, "Sequel"), (5, "Side Story"), (6, "Summary"), (7, "Alternative Version"));
            _xml[2] = Chained(2, "TV Series", "2002-01-01", 12, (1, "Prequel"));
            GivenLibrarySeries(1, 7);
            GivenLibrarySeries(2, 7);
            Mocker.GetMock<IAniDbCacheRepository>()
                  .Setup(c => c.FindByAniDbId(1))
                  .Returns(AniDbCache.Create(1, _xml[1], DateTime.UtcNow.AddDays(-30)));
            Mocker.GetMock<IAniDbCacheRepository>()
                  .Setup(c => c.FindByAniDbId(2))
                  .Returns(AniDbCache.Create(2, _xml[2], DateTime.UtcNow.AddDays(-30)));

            var chain = Subject.GetCachedMainStoryChain(7);

            chain.Select(e => e.AniDbId).Should().Equal(1, 2);
            _fetched.Should().BeEmpty();
        }

        [Test]
        public void should_publish_franchise_updated_event_on_update()
        {
            _franchises.Add(new Franchise { Id = 1, Title = "F", RootAniDbId = 1 });
            Mocker.GetMock<IFranchiseRepository>().Setup(r => r.Update(It.IsAny<Franchise>())).Returns<Franchise>(f => f);

            Subject.Update(_franchises[0]);

            Mocker.GetMock<IEventAggregator>().Verify(e => e.PublishEvent(It.IsAny<FranchiseUpdatedEvent>()), Times.Once());
        }

        [Test]
        public void should_not_publish_franchise_updated_event_when_recompute_changes_nothing()
        {
            GivenSnk();

            _franchises.Add(new Franchise { Id = 1, RootAniDbId = 9541, Title = "Shingeki no Kyojin" });
            GivenLibrarySeries(9541, 1);
            GivenLibrarySeries(10944, 1);

            Subject.Recompute(1);

            Mocker.GetMock<IEventAggregator>().Verify(e => e.PublishEvent(It.IsAny<FranchiseUpdatedEvent>()), Times.Never());
        }

        [Test]
        public void should_publish_franchise_updated_event_when_resolve_creates_a_franchise()
        {
            GivenSnk();

            Subject.GetOrCreateForSeries(GivenLibrarySeries(9541));

            Mocker.GetMock<IEventAggregator>().Verify(e => e.PublishEvent(It.IsAny<FranchiseUpdatedEvent>()), Times.AtLeastOnce());
        }

        [Test]
        public void should_publish_franchise_updated_event_when_resolve_changes_the_title()
        {
            GivenSnk();

            _franchises.Add(new Franchise { Id = 1, RootAniDbId = 9541, Title = "Old" });
            GivenLibrarySeries(9541, 1);
            GivenLibrarySeries(10944, 1);

            Subject.Recompute(1);

            Mocker.GetMock<IEventAggregator>().Verify(e => e.PublishEvent(It.IsAny<FranchiseUpdatedEvent>()), Times.Once());
        }

        [Test]
        public void should_count_missing_chain_entries()
        {
            _xml[1] = Chained(1, "TV Series", "2001-01-01", 12, (2, "Sequel"));
            _xml[2] = Chained(2, "TV Series", "2002-01-01", 12, (1, "Prequel"));
            GivenLibrarySeries(2, 7);

            Subject.GetMainStoryChain(7).Select(e => (e.AniDbId, e.SeriesId, e.EpisodeCount, e.AbsoluteOffset))
                   .Should().Equal((1, (int?)null, 12, 0), (2, 2, 12, 12));
            _fetched.Should().Contain(1);
        }

        [Test]
        public void should_offset_by_missing_middle_entry()
        {
            _xml[1] = Chained(1, "TV Series", "2001-01-01", 12, (2, "Sequel"));
            _xml[2] = Chained(2, "TV Series", "2002-01-01", 12, (1, "Prequel"), (3, "Sequel"));
            _xml[3] = Chained(3, "TV Series", "2003-01-01", 12, (2, "Prequel"));
            GivenLibrarySeries(1, 7);
            GivenLibrarySeries(3, 7);

            var chain = Subject.GetMainStoryChain(7);

            chain.Select(e => (e.AniDbId, e.SeriesId, e.AbsoluteOffset)).Should().Equal((1, 1, 0), (2, (int?)null, 12), (3, 3, 24));
        }

        [Test]
        public void should_not_start_chain_at_earlier_alternative_version_outside_library()
        {
            _xml[9] = Chained(9, "TV Series", "2000-01-01", 20, (1, "Alternative Version"));
            _xml[1] = Chained(1, "TV Series", "2001-01-01", 12, (2, "Sequel"), (9, "Alternative Version"));
            _xml[2] = Chained(2, "TV Series", "2002-01-01", 12, (1, "Prequel"));
            GivenLibrarySeries(1, 7);
            GivenLibrarySeries(2, 7);

            Subject.GetMainStoryChain(7).Select(e => (e.AniDbId, e.AbsoluteOffset)).Should().Equal((1, 0), (2, 12));
        }

        [Test]
        public void should_refetch_stale_unfinished_sibling_outside_library_once()
        {
            _xml[1] = Chained(1, "TV Series", "2001-01-01", 12, (2, "Sequel"));
            _xml[2] = Chained(2, "TV Series", "2002-01-01", 12, (1, "Prequel"));
            Mocker.GetMock<IAniDbCacheRepository>()
                  .Setup(c => c.FindByAniDbId(2))
                  .Returns(AniDbCache.Create(2, Chained(2, "TV Series", "2002-01-01", 0, (1, "Prequel")), DateTime.UtcNow.AddDays(-2)));
            GivenLibrarySeries(1, 7);

            var chain = Subject.GetMainStoryChain(7);

            _fetched.Count(a => a == 2).Should().Be(1);
            chain.Single(e => e.AniDbId == 2).EpisodeCount.Should().Be(12);
        }

        [Test]
        public void should_not_refetch_finished_sibling_outside_library()
        {
            var finished = Chained(2, "TV Series", "2002-01-01", 12, (1, "Prequel")).Replace("</startdate>", "</startdate><enddate>2002-03-01</enddate>");
            _xml[1] = Chained(1, "TV Series", "2001-01-01", 12, (2, "Sequel"));
            Mocker.GetMock<IAniDbCacheRepository>()
                  .Setup(c => c.FindByAniDbId(2))
                  .Returns(AniDbCache.Create(2, finished, DateTime.UtcNow.AddDays(-2)));
            GivenLibrarySeries(1, 7);

            Subject.GetMainStoryChain(7);

            _fetched.Should().NotContain(2);
        }

        [Test]
        public void should_fall_back_to_stale_data_when_refetch_of_unfinished_sibling_fails()
        {
            _xml[1] = Chained(1, "TV Series", "2001-01-01", 12, (2, "Sequel"));
            Mocker.GetMock<IAniDbCacheRepository>()
                  .Setup(c => c.FindByAniDbId(2))
                  .Returns(AniDbCache.Create(2, Chained(2, "TV Series", "2002-01-01", 12, (1, "Prequel")), DateTime.UtcNow.AddDays(-2)));
            Mocker.GetMock<IAniDbHttpClient>().Setup(c => c.GetAnimeXml(2)).Throws(new System.Net.WebException("timeout"));
            GivenLibrarySeries(1, 7);

            var chain = Subject.GetMainStoryChain(7);

            chain.Select(e => (e.AniDbId, e.EpisodeCount, e.AbsoluteOffset)).Should().Equal((1, 12, 0), (2, 12, 12));
            ExceptionVerification.ExpectedWarns(1);
        }

        [Test]
        public void should_not_refetch_unfinished_non_main_story_sibling()
        {
            _xml[1] = Chained(1, "TV Series", "2001-01-01", 12, (2, "Side Story"));
            Mocker.GetMock<IAniDbCacheRepository>()
                  .Setup(c => c.FindByAniDbId(2))
                  .Returns(AniDbCache.Create(2, Chained(2, "OVA", "2002-01-01", 0, (1, "Parent Story")), DateTime.UtcNow.AddDays(-2)));
            GivenLibrarySeries(1, 7);

            Subject.GetMainStoryChain(7).Select(e => e.AniDbId).Should().Equal(1);

            _fetched.Should().NotContain(2);
        }

        [Test]
        public void should_not_refetch_fresh_unfinished_sibling_outside_library()
        {
            _xml[1] = Chained(1, "TV Series", "2001-01-01", 12, (2, "Sequel"));
            Mocker.GetMock<IAniDbCacheRepository>()
                  .Setup(c => c.FindByAniDbId(2))
                  .Returns(AniDbCache.Create(2, Chained(2, "TV Series", "2002-01-01", 0, (1, "Prequel")), DateTime.UtcNow.AddHours(-2)));
            GivenLibrarySeries(1, 7);

            Subject.GetMainStoryChain(7);

            _fetched.Should().NotContain(2);
        }

        [Test]
        public void should_use_highest_regular_episode_when_count_unknown()
        {
            _xml[1] = Node(1, "TV Series", "2001-01-01", "One", (2, "Sequel"))
                .Replace("</type>", "</type><episodes><episode id=\"11\"><epno type=\"1\">1</epno></episode><episode id=\"12\"><epno type=\"1\">3</epno></episode><episode id=\"13\"><epno type=\"2\">S9</epno></episode></episodes>");
            _xml[2] = Chained(2, "TV Series", "2002-01-01", 12, (1, "Prequel"));
            GivenLibrarySeries(1, 7);

            Subject.GetMainStoryChain(7).Select(e => (e.AniDbId, e.EpisodeCount, e.AbsoluteOffset)).Should().Equal((1, 3, 0), (2, 12, 3));
        }

        [Test]
        public void should_return_empty_chain_for_empty_franchise()
        {
            Subject.GetMainStoryChain(7).Should().BeEmpty();
        }

        [Test]
        public void should_title_franchise_with_display_title_of_root_by_language_preference()
        {
            GivenSnk();
            Mocker.GetMock<IConfigService>().SetupGet(c => c.TitleLanguage).Returns(TitleLanguage.English);

            Subject.GetOrCreateForSeries(GivenLibrarySeries(9541)).Title.Should().Be("Attack on Titan");
        }

        [Test]
        public void should_fall_back_to_romaji_when_preferred_title_is_missing()
        {
            _xml[1] = Node(1, "TV Series", "2001-01-01", "Only Romaji");
            Mocker.GetMock<IConfigService>().SetupGet(c => c.TitleLanguage).Returns(TitleLanguage.Native);

            Subject.GetOrCreateForSeries(GivenLibrarySeries(1)).Title.Should().Be("Only Romaji");
        }

        [Test]
        public void should_recompute_franchise_titles_when_config_is_saved()
        {
            _franchises.Add(new Franchise { Id = 1, RootAniDbId = 9541, Title = "Shingeki no Kyojin" });
            Mocker.GetMock<IAniDbCacheRepository>()
                  .Setup(c => c.FindByAniDbId(9541))
                  .Returns(AniDbCache.Create(9541, ReadAllText("Files/AniDb/9541.xml"), DateTime.UtcNow.AddDays(-9)));
            Mocker.GetMock<IConfigService>().SetupGet(c => c.TitleLanguage).Returns(TitleLanguage.Native);

            Subject.HandleAsync(new ConfigSavedEvent());

            _franchises.Single().Title.Should().Be("進撃の巨人 attack on titan");
            Mocker.GetMock<IFranchiseRepository>().Verify(r => r.SetFields(It.IsAny<Franchise>(), It.IsAny<System.Linq.Expressions.Expression<Func<Franchise, object>>>()), Times.Once());
        }

        [Test]
        public void should_keep_title_untouched_when_it_did_not_change_on_config_saved()
        {
            _franchises.Add(new Franchise { Id = 1, RootAniDbId = 9541, Title = "Shingeki no Kyojin" });
            Mocker.GetMock<IAniDbCacheRepository>()
                  .Setup(c => c.FindByAniDbId(9541))
                  .Returns(AniDbCache.Create(9541, ReadAllText("Files/AniDb/9541.xml"), DateTime.UtcNow));

            Subject.HandleAsync(new ConfigSavedEvent());

            Mocker.GetMock<IFranchiseRepository>().Verify(r => r.SetFields(It.IsAny<Franchise>(), It.IsAny<System.Linq.Expressions.Expression<Func<Franchise, object>>>()), Times.Never());
        }

        [Test]
        public void should_skip_relative_that_fails_with_anidb_error()
        {
            GivenRealFixture(9541);
            GivenSnkRelatives();
            Mocker.GetMock<IAniDbHttpClient>().Setup(c => c.GetAnimeXml(10944)).Throws(new AniDbException("boom"));

            var franchise = Subject.GetOrCreateForSeries(GivenLibrarySeries(9541));

            franchise.RootAniDbId.Should().Be(9541);

            ExceptionVerification.ExpectedWarns(1);
        }

        [Test]
        public void should_skip_relative_that_times_out()
        {
            GivenRealFixture(9541);
            GivenSnkRelatives();
            Mocker.GetMock<IAniDbHttpClient>().Setup(c => c.GetAnimeXml(10944)).Throws(new TimeoutException());

            Subject.GetOrCreateForSeries(GivenLibrarySeries(9541)).RootAniDbId.Should().Be(9541);

            ExceptionVerification.ExpectedWarns(1);
        }

        [Test]
        public void should_still_fail_when_the_entry_itself_cannot_be_loaded()
        {
            Mocker.GetMock<IAniDbHttpClient>().Setup(c => c.GetAnimeXml(9541)).Throws(new AniDbException("boom"));

            Assert.Throws<AniDbException>(() => Subject.GetOrCreateForSeries(GivenLibrarySeries(9541)));
        }
    }
}
