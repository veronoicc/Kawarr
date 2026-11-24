using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.Franchises;
using NzbDrone.Core.MediaFiles.Commands;
using NzbDrone.Core.MediaFiles.Events;
using NzbDrone.Core.Messaging.Commands;
using NzbDrone.Core.Organizer;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Core.Tv;
using NzbDrone.Core.Tv.Events;
using NzbDrone.Core.WatchOrders;

namespace NzbDrone.Core.Test.WatchOrders
{
    [TestFixture]
    public class SpecialsPlacementServiceFixture : CoreTest<SpecialsPlacementService>
    {
        private const int Franchise = 1;
        private const int Tv = 9541;
        private const int Sequel = 10944;

        private List<Episode> _episodes;
        private WatchOrder _default;
        private WatchOrder _release;

        [SetUp]
        public void Setup()
        {
            _episodes = new List<Episode>();
            _episodes.AddRange(Enumerable.Range(1, 12).Select(n => Ep(1, 1, n, n.ToString())));
            _episodes.AddRange(Enumerable.Range(1, 4).Select(n => Ep(1, 0, n, "S" + n)));
            _episodes.AddRange(Enumerable.Range(1, 13).Select(n => Ep(2, 1, n, n.ToString())));

            // True Route: 9541:1-11, S1-S4, 10944:1-13
            _default = Order(WatchOrderKind.Custom, Items(Tv, "1", "2", "3", "4", "5", "6", "7", "8", "9", "10", "11").Concat(Items(Tv, "S1", "S2", "S3", "S4")).Concat(Items(Sequel, Enumerable.Range(1, 13).Select(n => n.ToString()).ToArray())));
            _release = Order(WatchOrderKind.Release, Items(Tv, Enumerable.Range(1, 12).Select(n => n.ToString()).ToArray()).Concat(Items(Sequel, Enumerable.Range(1, 13).Select(n => n.ToString()).ToArray())));

            Mocker.GetMock<ISeriesRepository>()
                  .Setup(s => s.FindByFranchiseId(Franchise))
                  .Returns(new List<Series> { new Series { Id = 1, AniDbId = Tv, FranchiseId = Franchise, Path = "/anime" }, new Series { Id = 2, AniDbId = Sequel, FranchiseId = Franchise, Path = "/anime" } });
            Mocker.GetMock<IEpisodeRepository>()
                  .Setup(e => e.GetEpisodesBySeriesIds(It.IsAny<List<int>>()))
                  .Returns(() => _episodes);
            Mocker.GetMock<INamingConfigService>().Setup(n => n.GetConfig()).Returns(NamingConfig.Default);
            Mocker.GetMock<IWatchOrderService>().Setup(w => w.GetDefault(Franchise)).Returns(() => _default);
            Mocker.GetMock<IWatchOrderService>().Setup(w => w.GetForFranchise(Franchise)).Returns(() => new List<WatchOrder> { _default, _release });
        }

        private static Episode Ep(int seriesId, int season, int number, string epno)
        {
            return new Episode
            {
                Id = (seriesId * 1000) + (season * 100) + number,
                SeriesId = seriesId,
                SeasonNumber = season,
                EpisodeNumber = number,
                AniDbEpisodeNumber = epno,
                EpisodeType = season == 0 ? AniDbEpisodeType.Special : AniDbEpisodeType.Regular,
                TmdbSeasonNumber = season == 0 ? (int?)null : seriesId,
                TmdbEpisodeNumber = season == 0 ? (int?)null : number
            };
        }

        private static IEnumerable<WatchOrderItem> Items(int aid, params string[] epnos)
        {
            return epnos.Select(e => new WatchOrderItem { AniDbId = aid, AniDbEpisodeNumber = e });
        }

        private static WatchOrder Order(WatchOrderKind kind, IEnumerable<WatchOrderItem> items)
        {
            var list = items.ToList();

            for (var i = 0; i < list.Count; i++)
            {
                list[i].Position = i;
            }

            return new WatchOrder { FranchiseId = Franchise, Kind = kind, Items = list };
        }

        private Episode Special(int n) => _episodes.Single(e => e.SeriesId == 1 && e.SeasonNumber == 0 && e.EpisodeNumber == n);

        [Test]
        public void should_place_specials_before_next_regular_episode()
        {
            Subject.Recompute(Franchise);

            foreach (var n in new[] { 1, 2, 3, 4 })
            {
                Special(n).AiredBeforeSeasonNumber.Should().Be(2);
                Special(n).AiredBeforeEpisodeNumber.Should().Be(1);
                Special(n).AiredAfterSeasonNumber.Should().BeNull();
            }
        }

        [Test]
        public void should_place_trailing_special_after_last_season()
        {
            _episodes.Add(Ep(1, 0, 5, "S5"));
            _default.Items.Add(new WatchOrderItem { AniDbId = Tv, AniDbEpisodeNumber = "S5", Position = _default.Items.Count });

            Subject.Recompute(Franchise);

            Special(5).AiredAfterSeasonNumber.Should().Be(2);
            Special(5).AiredBeforeSeasonNumber.Should().BeNull();
            Special(5).AiredBeforeEpisodeNumber.Should().BeNull();
        }

        [Test]
        public void should_skip_episodes_not_in_output_season_zero()
        {
            Subject.Recompute(Franchise);

            _episodes.Where(e => e.SeasonNumber == 1).Should().OnlyContain(e => e.AiredAfterSeasonNumber == null && e.AiredBeforeSeasonNumber == null && e.AiredBeforeEpisodeNumber == null);

            // Only the four specials changed, so only they are written
            Mocker.GetMock<IEpisodeRepository>().Verify(
                e => e.SetFields(It.Is<IList<Episode>>(l => l.Count == 4 && l.All(x => x.SeasonNumber == 0)), It.IsAny<Expression<Func<Episode, object>>[]>()),
                Times.Once());
        }

        [Test]
        public void should_not_write_when_nothing_changed()
        {
            Subject.Recompute(Franchise);
            Subject.Recompute(Franchise);

            Mocker.GetMock<IEpisodeRepository>().Verify(e => e.SetFields(It.IsAny<IList<Episode>>(), It.IsAny<Expression<Func<Episode, object>>[]>()), Times.Once());
        }

        [Test]
        public void should_use_release_order_for_specials_missing_from_default_order()
        {
            var extra = Ep(1, 0, 5, "S5");
            _episodes.Add(extra);

            // Release order: ... 9541:12, S5, 10944:1 ...
            var items = _release.Items.ToList();
            items.Insert(12, new WatchOrderItem { AniDbId = Tv, AniDbEpisodeNumber = "S5" });
            _release = Order(WatchOrderKind.Release, items);

            Subject.Recompute(Franchise);

            extra.AiredBeforeSeasonNumber.Should().Be(2);
            extra.AiredBeforeEpisodeNumber.Should().Be(1);
            Special(1).AiredBeforeSeasonNumber.Should().Be(2);
        }

        [Test]
        public void should_place_release_fallback_special_at_its_own_release_position()
        {
            var extra = Ep(1, 0, 5, "S5");
            _episodes.Add(extra);

            // Release order: ... 9541:11, S5, 9541:12, 10944:1 ... while the default order would put a special before 10944:1
            var items = _release.Items.ToList();
            items.Insert(11, new WatchOrderItem { AniDbId = Tv, AniDbEpisodeNumber = "S5" });
            _release = Order(WatchOrderKind.Release, items);

            Subject.Recompute(Franchise);

            extra.AiredBeforeSeasonNumber.Should().Be(1);
            extra.AiredBeforeEpisodeNumber.Should().Be(12);
            Special(1).AiredBeforeSeasonNumber.Should().Be(2);
        }

        [Test]
        public void should_rescan_only_the_entries_whose_rows_changed_and_stop_after_one_round()
        {
            Subject.Recompute(Franchise);
            Subject.Recompute(Franchise);

            Mocker.GetMock<IManageCommandQueue>().Verify(m => m.PushMany(It.Is<List<RescanSeriesCommand>>(l => l.Count == 1 && l[0].SeriesId == 1)), Times.Once());
            Mocker.GetMock<IManageCommandQueue>().Verify(m => m.PushMany(It.IsAny<List<RescanSeriesCommand>>()), Times.Once());
        }

        [Test]
        public void should_rescan_the_folder_owner_when_an_entry_is_removed()
        {
            Subject.Handle(new SeriesDeletedEvent(new List<Series> { new Series { Id = 2, FranchiseId = Franchise, Path = "/anime" } }, false, false));

            Mocker.GetMock<IManageCommandQueue>().Verify(m => m.PushMany(It.Is<List<RescanSeriesCommand>>(l => l.Count == 1 && l[0].SeriesId == 1)), Times.Once());
        }

        [Test]
        public void should_rescan_the_folder_owner_from_the_refresh_event_once_episodes_exist()
        {
            Settle();

            Subject.Handle(new EpisodeInfoRefreshedEvent(Entry(2, Sequel), new List<Episode> { Ep(2, 1, 99, "99") }, new List<Episode>(), new List<Episode>()));

            Mocker.GetMock<IManageCommandQueue>().Verify(m => m.PushMany(It.Is<List<RescanSeriesCommand>>(l => l.Count == 1 && l[0].SeriesId == 1)), Times.Once());
        }

        [Test]
        public void should_not_rescan_the_owner_when_a_non_root_entry_is_refreshed_without_episode_changes()
        {
            Settle();

            Subject.Handle(new EpisodeInfoRefreshedEvent(Entry(2, Sequel), new List<Episode>(), new List<Episode>(), new List<Episode>()));

            Mocker.GetMock<IManageCommandQueue>().Verify(m => m.PushMany(It.IsAny<List<RescanSeriesCommand>>()), Times.Never());
        }

        [Test]
        public void should_rescan_the_owner_when_the_non_owner_root_entry_is_refreshed()
        {
            Settle();
            Mocker.GetMock<IFranchiseRepository>().Setup(f => f.Find(Franchise)).Returns(new Franchise { Id = Franchise, RootAniDbId = Sequel });

            Subject.Handle(new EpisodeInfoRefreshedEvent(Entry(2, Sequel), new List<Episode>(), new List<Episode>(), new List<Episode>()));

            Mocker.GetMock<IManageCommandQueue>().Verify(m => m.PushMany(It.Is<List<RescanSeriesCommand>>(l => l.Count == 1 && l[0].SeriesId == 1)), Times.Once());
        }

        [Test]
        public void should_not_rescan_when_the_refreshed_entry_owns_the_folder_itself()
        {
            Settle();

            Subject.Handle(new EpisodeInfoRefreshedEvent(Entry(1, Tv), new List<Episode> { Ep(1, 1, 99, "99") }, new List<Episode>(), new List<Episode>()));

            Mocker.GetMock<IManageCommandQueue>().Verify(m => m.PushMany(It.IsAny<List<RescanSeriesCommand>>()), Times.Never());
        }

        [Test]
        public void should_queue_nothing_on_a_second_scan_pass()
        {
            Subject.Handle(new SeriesScannedEvent(Entry(1, Tv), new List<string>()));
            Subject.Handle(new SeriesScannedEvent(Entry(1, Tv), new List<string>()));

            Mocker.GetMock<IManageCommandQueue>().Verify(m => m.PushMany(It.IsAny<List<RescanSeriesCommand>>()), Times.Once());
        }

        [Test]
        public void should_not_queue_rescans_when_rescan_after_refresh_is_never()
        {
            Mocker.GetMock<IConfigService>().SetupGet(c => c.RescanAfterRefresh).Returns(RescanAfterRefreshType.Never);

            Subject.Recompute(Franchise);

            Special(1).AiredBeforeSeasonNumber.Should().Be(2);
            Mocker.GetMock<IManageCommandQueue>().Verify(m => m.PushMany(It.IsAny<List<RescanSeriesCommand>>()), Times.Never());
        }

        private static Series Entry(int id, int aniDbId) => new Series { Id = id, AniDbId = aniDbId, FranchiseId = Franchise, Path = "/anime" };

        // Placement computed once, queue history cleared: what follows is the event under test
        private void Settle()
        {
            Subject.Recompute(Franchise);
            Mocker.GetMock<IManageCommandQueue>().Invocations.Clear();
        }
    }
}
