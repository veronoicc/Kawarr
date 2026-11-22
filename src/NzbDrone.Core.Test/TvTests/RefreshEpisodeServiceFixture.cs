using System;
using System.Collections.Generic;
using System.Linq;
using FizzWare.NBuilder;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.MetadataSource;
using NzbDrone.Core.MetadataSource.AniDb;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Core.Tv;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.TvTests
{
    [TestFixture]
    public class RefreshEpisodeServiceFixture : CoreTest<RefreshEpisodeService>
    {
        private List<Episode> _insertedEpisodes;
        private List<Episode> _updatedEpisodes;
        private List<Episode> _deletedEpisodes;
        private Tuple<Series, List<Episode>> _oreimo;

        [OneTimeSetUp]
        public void TestFixture()
        {
            var anime = AniDbAnimeParser.Parse(ReadAllText("Files/AniDb/7525.xml"));
            var (series, episodes) = AniDbSeriesMapper.Map(anime, null, null, TitleLanguage.Romaji);

            // Regular episodes only.
            episodes.RemoveAll(e => e.SeasonNumber == 0);

            _oreimo = Tuple.Create(series, episodes);
        }

        private List<Episode> GetEpisodes()
        {
            return _oreimo.Item2.JsonClone();
        }

        private Series GetSeries()
        {
            var series = _oreimo.Item1.JsonClone();

            return series;
        }

        private Series GetAnimeSeries()
        {
            var series = Builder<Series>.CreateNew().Build();
            series.AbsoluteOffset = 0;
            series.AbsoluteOffsetOverride = null;

            return series;
        }

        // NBuilder leaves AniDbEpisodeId at 0, but episodes are matched by it.
        private static List<Episode> WithUniqueIds(List<Episode> episodes)
        {
            for (var i = 0; i < episodes.Count; i++)
            {
                episodes[i].AniDbEpisodeId = i + 1;
            }

            return episodes;
        }

        [SetUp]
        public void Setup()
        {
            _insertedEpisodes = new List<Episode>();
            _updatedEpisodes = new List<Episode>();
            _deletedEpisodes = new List<Episode>();

            Mocker.GetMock<IEpisodeService>().Setup(c => c.InsertMany(It.IsAny<List<Episode>>()))
                .Callback<List<Episode>>(e => _insertedEpisodes = e);

            Mocker.GetMock<IEpisodeService>().Setup(c => c.UpdateMany(It.IsAny<List<Episode>>()))
                .Callback<List<Episode>>(e => _updatedEpisodes = e);

            Mocker.GetMock<IEpisodeService>().Setup(c => c.DeleteMany(It.IsAny<List<Episode>>()))
                .Callback<List<Episode>>(e => _deletedEpisodes = e);
        }

        [Test]
        public void should_create_all_when_no_existing_episodes()
        {
            Mocker.GetMock<IEpisodeService>().Setup(c => c.GetEpisodeBySeries(It.IsAny<int>()))
                .Returns(new List<Episode>());

            Subject.RefreshEpisodeInfo(GetSeries(), GetEpisodes());

            _insertedEpisodes.Should().HaveSameCount(GetEpisodes());
            _updatedEpisodes.Should().BeEmpty();
            _deletedEpisodes.Should().BeEmpty();

            ExceptionVerification.ExpectedWarns(1);
        }

        [Test]
        public void should_update_all_when_all_existing_episodes()
        {
            Mocker.GetMock<IEpisodeService>().Setup(c => c.GetEpisodeBySeries(It.IsAny<int>()))
                .Returns(GetEpisodes());

            Subject.RefreshEpisodeInfo(GetSeries(), GetEpisodes());

            _insertedEpisodes.Should().BeEmpty();
            _updatedEpisodes.Should().HaveSameCount(GetEpisodes());
            _deletedEpisodes.Should().BeEmpty();
        }

        [Test]
        public void should_delete_all_when_all_existing_episodes_are_gone_from_datasource()
        {
            Mocker.GetMock<IEpisodeService>().Setup(c => c.GetEpisodeBySeries(It.IsAny<int>()))
                .Returns(GetEpisodes());

            Subject.RefreshEpisodeInfo(GetSeries(), new List<Episode>());

            _insertedEpisodes.Should().BeEmpty();
            _updatedEpisodes.Should().BeEmpty();
            _deletedEpisodes.Should().HaveSameCount(GetEpisodes());
        }

        [Test]
        public void should_delete_duplicated_episodes_based_on_season_episode_number()
        {
            var duplicateEpisodes = GetEpisodes().Skip(5).Take(2).ToList();

            Mocker.GetMock<IEpisodeService>().Setup(c => c.GetEpisodeBySeries(It.IsAny<int>()))
                .Returns(GetEpisodes().Union(duplicateEpisodes).ToList());

            Subject.RefreshEpisodeInfo(GetSeries(), GetEpisodes());

            _insertedEpisodes.Should().BeEmpty();
            _updatedEpisodes.Should().HaveSameCount(GetEpisodes());
            _deletedEpisodes.Should().HaveSameCount(duplicateEpisodes);
        }

        [Test]
        public void should_not_change_monitored_status_for_existing_episodes()
        {
            var series = GetSeries();
            series.Seasons = new List<Season>();
            series.Seasons.Add(new Season { SeasonNumber = 1, Monitored = false });

            var episodes = GetEpisodes();

            episodes.ForEach(e => e.Monitored = true);

            Mocker.GetMock<IEpisodeService>().Setup(c => c.GetEpisodeBySeries(It.IsAny<int>()))
                .Returns(episodes);

            Subject.RefreshEpisodeInfo(series, GetEpisodes());

            _updatedEpisodes.Should().HaveSameCount(GetEpisodes());
            _updatedEpisodes.Should().OnlyContain(e => e.Monitored == true);
        }

        [Test]
        public void should_not_set_monitored_status_for_old_episodes_to_false_if_episodes_existed()
        {
            var series = GetSeries();
            series.Seasons = new List<Season>();
            series.Seasons.Add(new Season { SeasonNumber = 1, Monitored = true });

            var episodes = GetEpisodes().OrderBy(v => v.SeasonNumber).ThenBy(v => v.EpisodeNumber).Take(5).ToList();

            episodes[1].AirDateUtc = DateTime.UtcNow.AddDays(-15);
            episodes[2].AirDateUtc = DateTime.UtcNow.AddDays(-10);
            episodes[3].AirDateUtc = DateTime.UtcNow.AddDays(1);

            var existingEpisodes = episodes.Skip(4).ToList();

            Mocker.GetMock<IEpisodeService>().Setup(c => c.GetEpisodeBySeries(It.IsAny<int>()))
                .Returns(existingEpisodes);

            Subject.RefreshEpisodeInfo(series, episodes);

            _insertedEpisodes = _insertedEpisodes.OrderBy(v => v.EpisodeNumber).ToList();

            _insertedEpisodes.Should().HaveCount(4);
            _insertedEpisodes[0].Monitored.Should().Be(true);
            _insertedEpisodes[1].Monitored.Should().Be(true);
            _insertedEpisodes[2].Monitored.Should().Be(true);
            _insertedEpisodes[3].Monitored.Should().Be(true);

            ExceptionVerification.ExpectedWarns(1);
        }

        [Test]
        public void should_remove_duplicate_remote_episodes_before_processing()
        {
            Mocker.GetMock<IEpisodeService>().Setup(c => c.GetEpisodeBySeries(It.IsAny<int>()))
                .Returns(new List<Episode>());

            var episodes = Builder<Episode>.CreateListOfSize(5)
                                           .TheFirst(2)
                                           .With(e => e.SeasonNumber = 1)
                                           .With(e => e.EpisodeNumber = 1)
                                           .Build()
                                           .ToList();

            Subject.RefreshEpisodeInfo(GetSeries(), episodes);

            _insertedEpisodes.Should().HaveCount(episodes.Count - 1);
            _updatedEpisodes.Should().BeEmpty();
            _deletedEpisodes.Should().BeEmpty();
        }

        [Test]
        public void should_set_absolute_episode_number_for_anime()
        {
            var episodes = Builder<Episode>.CreateListOfSize(3).Build().ToList();

            Mocker.GetMock<IEpisodeService>().Setup(c => c.GetEpisodeBySeries(It.IsAny<int>()))
                .Returns(new List<Episode>());

            Subject.RefreshEpisodeInfo(GetAnimeSeries(), episodes);

            _insertedEpisodes.All(e => e.AbsoluteEpisodeNumber.HasValue).Should().BeTrue();
            _updatedEpisodes.Should().BeEmpty();
            _deletedEpisodes.Should().BeEmpty();
        }

        [Test]
        public void should_set_absolute_episode_number_even_if_not_previously_set_for_anime()
        {
            var episodes = Builder<Episode>.CreateListOfSize(3).Build().ToList();
            WithUniqueIds(episodes);

            var existingEpisodes = episodes.JsonClone();
            existingEpisodes.ForEach(e => e.AbsoluteEpisodeNumber = null);

            Mocker.GetMock<IEpisodeService>().Setup(c => c.GetEpisodeBySeries(It.IsAny<int>()))
                .Returns(existingEpisodes);

            Subject.RefreshEpisodeInfo(GetAnimeSeries(), episodes);

            _insertedEpisodes.Should().BeEmpty();
            _updatedEpisodes.All(e => e.AbsoluteEpisodeNumber.HasValue).Should().BeTrue();
            _deletedEpisodes.Should().BeEmpty();
        }

        [Test]
        public void should_ignore_episodes_with_no_absolute_episode_in_distinct_by_absolute()
        {
            var episodes = Builder<Episode>.CreateListOfSize(10)
                                           .Build()
                                           .ToList();

            episodes[0].AbsoluteEpisodeNumber = null;
            episodes[1].AbsoluteEpisodeNumber = null;
            episodes[2].AbsoluteEpisodeNumber = null;
            episodes[3].AbsoluteEpisodeNumber = null;
            episodes[4].AbsoluteEpisodeNumber = null;

            Mocker.GetMock<IEpisodeService>().Setup(c => c.GetEpisodeBySeries(It.IsAny<int>()))
                .Returns(new List<Episode>());

            Subject.RefreshEpisodeInfo(GetAnimeSeries(), episodes);

            _insertedEpisodes.Should().HaveCount(episodes.Count);
        }

        [Test]
        public void should_override_empty_airdate_for_direct_to_dvd()
        {
            var series = GetSeries();
            series.Status = SeriesStatusType.Ended;

            var episodes = Builder<Episode>.CreateListOfSize(10)
                                           .All()
                                           .With(v => v.AirDateUtc = null)
                                           .BuildListOfNew();

            Mocker.GetMock<IEpisodeService>().Setup(c => c.GetEpisodeBySeries(It.IsAny<int>()))
                .Returns(new List<Episode>());

            List<Episode> updateEpisodes = null;
            Mocker.GetMock<IEpisodeService>().Setup(c => c.InsertMany(It.IsAny<List<Episode>>()))
                .Callback<List<Episode>>(c => updateEpisodes = c);

            Subject.RefreshEpisodeInfo(series, episodes);

            updateEpisodes.Should().NotBeNull();
            updateEpisodes.Should().NotBeEmpty();
            updateEpisodes.All(v => v.AirDateUtc.HasValue).Should().BeTrue();
        }

        [Test]
        public void should_use_tba_for_episode_title_when_null()
        {
            Mocker.GetMock<IEpisodeService>().Setup(c => c.GetEpisodeBySeries(It.IsAny<int>()))
                .Returns(new List<Episode>());

            var episodes = Builder<Episode>.CreateListOfSize(1)
                                           .All()
                                           .With(e => e.Title = null)
                                           .Build()
                                           .ToList();

            Subject.RefreshEpisodeInfo(GetSeries(), episodes);

            _insertedEpisodes.First().Title.Should().Be("TBA");
        }

        [Test]
        public void should_update_air_date_when_multiple_episodes_air_on_the_same_day()
        {
            Mocker.GetMock<IEpisodeService>().Setup(c => c.GetEpisodeBySeries(It.IsAny<int>()))
                .Returns(new List<Episode>());

            var now = DateTime.UtcNow;
            var series = GetSeries();

            var episodes = Builder<Episode>.CreateListOfSize(2)
                                           .All()
                                           .With(e => e.SeasonNumber = 1)
                                           .With(e => e.AirDate = now.ToShortDateString())
                                           .With(e => e.AirDateUtc = now)
                                           .Build()
                                           .ToList();

            Subject.RefreshEpisodeInfo(series, episodes);

            _insertedEpisodes.First().AirDateUtc.Value.ToString("s").Should().Be(episodes.First().AirDateUtc.Value.ToString("s"));
            _insertedEpisodes.Last().AirDateUtc.Value.ToString("s").Should().Be(episodes.First().AirDateUtc.Value.AddMinutes(series.Runtime).ToString("s"));
        }

        [Test]
        public void should_not_update_air_date_when_more_than_three_episodes_air_on_the_same_day()
        {
            Mocker.GetMock<IEpisodeService>().Setup(c => c.GetEpisodeBySeries(It.IsAny<int>()))
                .Returns(new List<Episode>());

            var now = DateTime.UtcNow;
            var series = GetSeries();

            var episodes = Builder<Episode>.CreateListOfSize(4)
                                           .All()
                                           .With(e => e.SeasonNumber = 1)
                                           .With(e => e.AirDate = now.ToShortDateString())
                                           .With(e => e.AirDateUtc = now)
                                           .Build()
                                           .ToList();

            Subject.RefreshEpisodeInfo(series, episodes);

            _insertedEpisodes.Should().OnlyContain(e => e.AirDateUtc.Value.ToString("s") == episodes.First().AirDateUtc.Value.ToString("s"));
        }

        [Test]
        public void should_match_episodes_by_anidb_episode_id()
        {
            var episodes = Builder<Episode>.CreateListOfSize(2)
                .Build()
                .ToList();
            WithUniqueIds(episodes);

            episodes[0].AbsoluteEpisodeNumber = null;
            episodes[0].AniDbEpisodeId.Should().NotBe(episodes[1].AniDbEpisodeId);

            var existingEpisode = new Episode
            {
                AniDbEpisodeId = episodes[0].AniDbEpisodeId,
                SeasonNumber = 9,
                EpisodeNumber = 99,
                AbsoluteEpisodeNumber = episodes[1].AbsoluteEpisodeNumber
            };

            Mocker.GetMock<IEpisodeService>().Setup(c => c.GetEpisodeBySeries(It.IsAny<int>()))
                .Returns(new List<Episode> { existingEpisode });

            Subject.RefreshEpisodeInfo(GetAnimeSeries(), episodes);

            _updatedEpisodes.Should().ContainSingle().Which.Should().BeSameAs(existingEpisode);
            _updatedEpisodes.First().SeasonNumber.Should().Be(episodes[0].SeasonNumber);
            _updatedEpisodes.First().EpisodeNumber.Should().Be(episodes[0].EpisodeNumber);
            _updatedEpisodes.First().AbsoluteEpisodeNumber.Should().Be(episodes[0].AbsoluteEpisodeNumber);

            _insertedEpisodes.Should().ContainSingle();
            _insertedEpisodes.First().AniDbEpisodeId.Should().Be(episodes[1].AniDbEpisodeId);
            _insertedEpisodes.First().SeasonNumber.Should().Be(episodes[1].SeasonNumber);
            _insertedEpisodes.First().EpisodeNumber.Should().Be(episodes[1].EpisodeNumber);
            _insertedEpisodes.First().AbsoluteEpisodeNumber.Should().Be(episodes[1].AbsoluteEpisodeNumber);
        }

        [Test]
        public void should_not_match_episodes_by_season_and_episode_number_alone()
        {
            var episodes = Builder<Episode>.CreateListOfSize(1).Build().ToList();

            var existingEpisode = new Episode
            {
                AniDbEpisodeId = episodes[0].AniDbEpisodeId + 1000,
                SeasonNumber = episodes[0].SeasonNumber,
                EpisodeNumber = episodes[0].EpisodeNumber
            };

            Mocker.GetMock<IEpisodeService>().Setup(c => c.GetEpisodeBySeries(It.IsAny<int>()))
                .Returns(new List<Episode> { existingEpisode });

            Subject.RefreshEpisodeInfo(GetAnimeSeries(), episodes);

            _updatedEpisodes.Should().BeEmpty();
            _insertedEpisodes.Should().ContainSingle();
            _deletedEpisodes.Should().ContainSingle().Which.Should().BeSameAs(existingEpisode);
        }

        [Test]
        public void should_add_extras_unmonitored_and_regular_episodes_monitored()
        {
            var series = GetSeries();
            series.Seasons = new List<Season> { new Season { SeasonNumber = 0, Monitored = true }, new Season { SeasonNumber = 1, Monitored = true } };

            var episodes = new List<Episode>
            {
                new Episode { AniDbEpisodeId = 1, SeasonNumber = 1, EpisodeNumber = 1, EpisodeType = AniDbEpisodeType.Regular },
                new Episode { AniDbEpisodeId = 2, SeasonNumber = 0, EpisodeNumber = 1, EpisodeType = AniDbEpisodeType.Special },
                new Episode { AniDbEpisodeId = 3, SeasonNumber = 0, EpisodeNumber = 101, EpisodeType = AniDbEpisodeType.Credit },
                new Episode { AniDbEpisodeId = 4, SeasonNumber = 0, EpisodeNumber = 201, EpisodeType = AniDbEpisodeType.Trailer },
                new Episode { AniDbEpisodeId = 5, SeasonNumber = 0, EpisodeNumber = 301, EpisodeType = AniDbEpisodeType.Parody },
                new Episode { AniDbEpisodeId = 6, SeasonNumber = 0, EpisodeNumber = 401, EpisodeType = AniDbEpisodeType.Other }
            };

            Mocker.GetMock<IEpisodeService>().Setup(c => c.GetEpisodeBySeries(It.IsAny<int>()))
                .Returns(new List<Episode>());

            Subject.RefreshEpisodeInfo(series, episodes);

            _insertedEpisodes.Where(e => e.EpisodeType == AniDbEpisodeType.Regular || e.EpisodeType == AniDbEpisodeType.Special)
                             .Should().OnlyContain(e => e.Monitored);
            _insertedEpisodes.Where(e => e.EpisodeType != AniDbEpisodeType.Regular && e.EpisodeType != AniDbEpisodeType.Special)
                             .Should().HaveCount(4).And.OnlyContain(e => !e.Monitored);
        }

        [Test]
        public void should_keep_episodes_that_share_an_anidb_address_but_have_different_ids()
        {
            // One Piece: P101 and O1 both map to (0, 401).
            var episodes = new List<Episode>
            {
                new Episode { AniDbEpisodeId = 10, SeasonNumber = 0, EpisodeNumber = 401, EpisodeType = AniDbEpisodeType.Parody, AniDbEpisodeNumber = "P101" },
                new Episode { AniDbEpisodeId = 11, SeasonNumber = 0, EpisodeNumber = 401, EpisodeType = AniDbEpisodeType.Other, AniDbEpisodeNumber = "O1" },
                new Episode { AniDbEpisodeId = 11, SeasonNumber = 0, EpisodeNumber = 401, EpisodeType = AniDbEpisodeType.Other, AniDbEpisodeNumber = "O1" }
            };

            Mocker.GetMock<IEpisodeService>().Setup(c => c.GetEpisodeBySeries(It.IsAny<int>()))
                .Returns(new List<Episode>());

            Subject.RefreshEpisodeInfo(GetAnimeSeries(), episodes);

            _insertedEpisodes.Select(e => e.AniDbEpisodeId).Should().BeEquivalentTo(new[] { 10, 11 });
        }

        [Test]
        public void should_apply_absolute_offset_to_regular_episodes_only()
        {
            var series = GetAnimeSeries();
            series.AbsoluteOffset = 12;

            var episodes = new List<Episode>
            {
                new Episode { AniDbEpisodeId = 1, SeasonNumber = 1, EpisodeNumber = 1, EpisodeType = AniDbEpisodeType.Regular, AbsoluteEpisodeNumber = 1 },
                new Episode { AniDbEpisodeId = 2, SeasonNumber = 0, EpisodeNumber = 1, EpisodeType = AniDbEpisodeType.Special }
            };

            Mocker.GetMock<IEpisodeService>().Setup(c => c.GetEpisodeBySeries(It.IsAny<int>()))
                .Returns(new List<Episode>());

            Subject.RefreshEpisodeInfo(series, episodes);

            _insertedEpisodes.Single(e => e.AniDbEpisodeId == 1).AbsoluteEpisodeNumber.Should().Be(13);
            _insertedEpisodes.Single(e => e.AniDbEpisodeId == 2).AbsoluteEpisodeNumber.Should().BeNull();

            series.AbsoluteOffsetOverride = 100;
            _insertedEpisodes.Clear();
            Mocker.GetMock<IEpisodeService>().Setup(c => c.GetEpisodeBySeries(It.IsAny<int>()))
                .Returns(new List<Episode>());

            Subject.RefreshEpisodeInfo(series, episodes);

            _insertedEpisodes.Single(e => e.AniDbEpisodeId == 1).AbsoluteEpisodeNumber.Should().Be(101);
        }

        [Test]
        public void should_not_overwrite_user_or_scheduler_owned_episode_fields()
        {
            var existing = new Episode
            {
                AniDbEpisodeId = 1,
                IsFiller = true,
                IsRecap = true,
                FractionalNumber = 5.5m,
                StreamAirDateUtc = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc),
                DelayedUntilUtc = new DateTime(2020, 1, 2, 0, 0, 0, DateTimeKind.Utc),
                AiredBeforeSeasonNumber = 2,
                AiredBeforeEpisodeNumber = 1
            };

            var remote = new Episode { AniDbEpisodeId = 1, SeasonNumber = 1, EpisodeNumber = 1, EpisodeType = AniDbEpisodeType.Regular, AbsoluteEpisodeNumber = 1, FractionalNumber = 1.5m };

            Mocker.GetMock<IEpisodeService>().Setup(c => c.GetEpisodeBySeries(It.IsAny<int>()))
                .Returns(new List<Episode> { existing });

            Subject.RefreshEpisodeInfo(GetAnimeSeries(), new List<Episode> { remote });

            existing.IsFiller.Should().BeTrue();
            existing.IsRecap.Should().BeTrue();
            existing.FractionalNumber.Should().Be(5.5m);
            existing.StreamAirDateUtc.Should().NotBeNull();
            existing.DelayedUntilUtc.Should().NotBeNull();
            existing.AiredBeforeSeasonNumber.Should().Be(2);
            existing.AiredBeforeEpisodeNumber.Should().Be(1);
        }

        [Test]
        public void should_mark_updated_episodes_that_have_newly_added_absolute_episode_number()
        {
            var episodes = Builder<Episode>.CreateListOfSize(3)
                .Build()
                .ToList();
            WithUniqueIds(episodes);

            var existingEpisodes = new List<Episode>
            {
                episodes[0],
                episodes[1]
            };

            existingEpisodes[0].AbsoluteEpisodeNumber = null;

            Mocker.GetMock<IEpisodeService>().Setup(c => c.GetEpisodeBySeries(It.IsAny<int>()))
                .Returns(existingEpisodes);

            Subject.RefreshEpisodeInfo(GetAnimeSeries(), episodes);

            _updatedEpisodes.First().SeasonNumber.Should().Be(episodes[1].SeasonNumber);
            _updatedEpisodes.First().EpisodeNumber.Should().Be(episodes[1].EpisodeNumber);
            _updatedEpisodes.First().AbsoluteEpisodeNumber.Should().NotBeNull();
            _updatedEpisodes.First().AbsoluteEpisodeNumberAdded.Should().BeTrue();

            _insertedEpisodes.Any(e => e.AbsoluteEpisodeNumberAdded).Should().BeFalse();
        }

        [Test]
        public void should_monitor_new_episode_if_season_is_monitored()
        {
            var series = GetSeries();
            series.Seasons = new List<Season>();
            series.Seasons.Add(new Season { SeasonNumber = 1, Monitored = true });

            var episodes = Builder<Episode>.CreateListOfSize(2)
                .All()
                .With(e => e.SeasonNumber = 1)
                .With(e => e.EpisodeType = AniDbEpisodeType.Regular)
                .Build()
                .ToList();
            WithUniqueIds(episodes);

            var existingEpisode = new Episode
            {
                AniDbEpisodeId = episodes[0].AniDbEpisodeId,
                SeasonNumber = episodes[0].SeasonNumber,
                EpisodeNumber = episodes[0].EpisodeNumber,
                Monitored = true
            };

            Mocker.GetMock<IEpisodeService>().Setup(c => c.GetEpisodeBySeries(It.IsAny<int>()))
                .Returns(new List<Episode> { existingEpisode });

            Subject.RefreshEpisodeInfo(series, episodes);

            _updatedEpisodes.Should().HaveCount(1);
            _insertedEpisodes.Should().HaveCount(1);
            _insertedEpisodes.Should().OnlyContain(e => e.Monitored == true);
        }

        [Test]
        public void should_not_monitor_new_episode_if_season_is_not_monitored()
        {
            var series = GetSeries();
            series.Seasons = new List<Season>();
            series.Seasons.Add(new Season { SeasonNumber = 1, Monitored = false });

            var episodes = Builder<Episode>.CreateListOfSize(2)
                .All()
                .With(e => e.SeasonNumber = 1)
                .With(e => e.EpisodeType = AniDbEpisodeType.Regular)
                .Build()
                .ToList();
            WithUniqueIds(episodes);

            var existingEpisode = new Episode
            {
                AniDbEpisodeId = episodes[0].AniDbEpisodeId,
                SeasonNumber = episodes[0].SeasonNumber,
                EpisodeNumber = episodes[0].EpisodeNumber,
                Monitored = true
            };

            Mocker.GetMock<IEpisodeService>().Setup(c => c.GetEpisodeBySeries(It.IsAny<int>()))
                .Returns(new List<Episode> { existingEpisode });

            Subject.RefreshEpisodeInfo(series, episodes);

            _updatedEpisodes.Should().HaveCount(1);
            _insertedEpisodes.Should().HaveCount(1);
            _insertedEpisodes.Should().OnlyContain(e => e.Monitored == false);
        }
    }
}
