using System.Collections.Generic;
using System.Linq;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.MetadataSource.Tmdb;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Core.Tv;
using NzbDrone.Core.Tv.Events;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.TvTests
{
    [TestFixture]
    public class ArcServiceFixture : CoreTest<ArcService>
    {
        private Series _series;
        private List<Arc> _stored;
        private List<Arc> _inserted;
        private List<Arc> _updated;
        private List<Arc> _deleted;

        [SetUp]
        public void Setup()
        {
            _series = new Series { Id = 1, TmdbId = 5 };
            _stored = new List<Arc>();
            _inserted = new List<Arc>();
            _updated = new List<Arc>();
            _deleted = new List<Arc>();

            Mocker.GetMock<ISeriesService>().Setup(s => s.GetSeries(1)).Returns(_series);
            Mocker.GetMock<IArcRepository>().Setup(r => r.FindBySeriesId(1)).Returns(() => _stored.ToList());
            Mocker.GetMock<IArcRepository>().Setup(r => r.InsertMany(It.IsAny<IList<Arc>>())).Callback<IList<Arc>>(a => _inserted.AddRange(a));
            Mocker.GetMock<IArcRepository>().Setup(r => r.UpdateMany(It.IsAny<IList<Arc>>())).Callback<IList<Arc>>(a => _updated.AddRange(a));
            Mocker.GetMock<IArcRepository>().Setup(r => r.DeleteMany(It.IsAny<List<Arc>>())).Callback<List<Arc>>(a =>
            {
                _deleted.AddRange(a);
                _stored.RemoveAll(a.Contains);
            });
            Mocker.GetMock<IConfigService>().SetupGet(c => c.TmdbApiKey).Returns(string.Empty);
        }

        private void GivenTmdbKey()
        {
            Mocker.GetMock<IConfigService>().SetupGet(c => c.TmdbApiKey).Returns("key");
        }

        private void GivenEpisodes(int count, int splitAfter = 100)
        {
            Mocker.GetMock<IEpisodeService>()
                  .Setup(e => e.GetEpisodeBySeries(1))
                  .Returns(Enumerable.Range(1, count)
                                     .Select(n => new Episode
                                     {
                                         SeriesId = 1,
                                         SeasonNumber = 1,
                                         EpisodeNumber = n,
                                         EpisodeType = AniDbEpisodeType.Regular,
                                         TmdbSeasonNumber = n <= splitAfter ? 1 : 2,
                                         TmdbEpisodeNumber = n
                                     })
                                     .ToList());
        }

        private static Arc Stored(int id, string name, int order, int start, int end, ArcSource source = ArcSource.Tmdb)
        {
            return new Arc { Id = id, SeriesId = 1, Name = name, Order = order, StartEpisode = start, EndEpisode = end, Source = source };
        }

        [Test]
        public void should_group_by_tmdb_season()
        {
            GivenEpisodes(150);
            GivenTmdbKey();
            Mocker.GetMock<ITmdbClient>().Setup(t => t.GetSeason(5, 1)).Returns(new TmdbSeason { Name = "East Blue" });
            Mocker.GetMock<ITmdbClient>().Setup(t => t.GetSeason(5, 2)).Returns(new TmdbSeason { Name = "Alabasta" });

            Subject.Recompute(1);

            _inserted.Select(a => (a.Name, a.Order, a.StartEpisode, a.EndEpisode, a.Source))
                     .Should().Equal(("East Blue", 1, 1, 100, ArcSource.Tmdb), ("Alabasta", 2, 101, 150, ArcSource.Tmdb));
        }

        [Test]
        public void should_name_arcs_without_tmdb_key()
        {
            GivenEpisodes(150);

            Subject.Recompute(1);

            _inserted.Select(a => a.Name).Should().Equal("Arc 1", "Arc 2");
            Mocker.GetMock<ITmdbClient>().VerifyNoOtherCalls();
        }

        [Test]
        public void should_keep_manual_arcs()
        {
            GivenEpisodes(150);
            var manual = Stored(1, "Mine", 1, 1, 10, ArcSource.Manual);
            var computed = Stored(2, "Arc 1", 1, 1, 100);
            _stored.AddRange(new[] { manual, computed });

            Subject.Recompute(1);

            _inserted.Should().BeEmpty();
            _deleted.Should().Equal(computed);
        }

        [Test]
        public void should_skip_entries_with_100_or_fewer_episodes()
        {
            GivenEpisodes(100);

            Subject.Recompute(1);

            _inserted.Should().BeEmpty();
        }

        [Test]
        public void should_replace_all_arcs_with_manual_arcs()
        {
            var manual = Stored(1, "Old", 1, 1, 10, ArcSource.Manual);
            var computed = Stored(2, "Arc 1", 2, 11, 100);
            _stored.AddRange(new[] { manual, computed });

            Subject.SetManualArcs(1, new List<Arc> { new Arc { Name = "New", StartEpisode = 1, EndEpisode = 50 } });

            _deleted.Should().BeEquivalentTo(new[] { manual, computed });
            _inserted.Should().ContainSingle().Which.Source.Should().Be(ArcSource.Manual);
        }

        [Test]
        public void should_drop_manual_arcs_and_recompute_when_list_is_empty()
        {
            GivenEpisodes(150);
            var manual = Stored(1, "Old", 1, 1, 10, ArcSource.Manual);
            _stored.Add(manual);

            Subject.SetManualArcs(1, new List<Arc>());

            _deleted.Should().Equal(manual);
            _inserted.Select(a => a.Source).Should().OnlyContain(s => s == ArcSource.Tmdb);
            _inserted.Should().HaveCount(2);
        }

        [Test]
        public void should_keep_arcs_when_tmdb_fails_transiently()
        {
            GivenEpisodes(150);
            GivenTmdbKey();
            _stored.AddRange(new[] { Stored(1, "East Blue", 1, 1, 100), Stored(2, "Alabasta", 2, 101, 150) });
            Mocker.GetMock<ITmdbClient>().Setup(t => t.GetSeason(It.IsAny<int>(), It.IsAny<int>())).Throws(new TmdbException("down"));

            Subject.Recompute(1);

            _deleted.Should().BeEmpty();
            _inserted.Should().BeEmpty();
            _updated.Should().BeEmpty();
            _stored.Select(a => a.Name).Should().Equal("East Blue", "Alabasta");
            Mocker.GetMock<ITmdbClient>().VerifyNoOtherCalls();
        }

        [Test]
        public void should_only_ask_tmdb_for_new_seasons_and_update_changed_rows_in_place()
        {
            GivenEpisodes(160);
            GivenTmdbKey();
            var first = Stored(1, "East Blue", 1, 1, 100);
            var second = Stored(2, "Alabasta", 2, 101, 150);
            _stored.AddRange(new[] { first, second });
            Mocker.GetMock<ITmdbClient>().Setup(t => t.GetSeason(5, 2)).Returns(new TmdbSeason { Name = "Alabasta" });

            Subject.Recompute(1);

            Mocker.GetMock<ITmdbClient>().Verify(t => t.GetSeason(5, 1), Times.Never());
            _updated.Should().Equal(second);
            second.EndEpisode.Should().Be(160);
            _inserted.Should().BeEmpty();
            _deleted.Should().BeEmpty();
        }

        [Test]
        public void should_fall_back_to_arc_name_for_a_new_season_when_tmdb_fails()
        {
            GivenEpisodes(150);
            GivenTmdbKey();
            _stored.Add(Stored(1, "East Blue", 1, 1, 100));
            Mocker.GetMock<ITmdbClient>().Setup(t => t.GetSeason(5, 2)).Throws(new TmdbException("down"));

            Subject.Recompute(1);

            _inserted.Should().ContainSingle().Which.Name.Should().Be("Arc 2");
            ExceptionVerification.ExpectedWarns(1);
        }

        [Test]
        public void should_delete_arcs_of_deleted_series()
        {
            var arc = Stored(1, "Arc 1", 1, 1, 100);
            _stored.Add(arc);

            Subject.Handle(new SeriesDeletedEvent(new List<Series> { _series }, false, false));

            _deleted.Should().Equal(arc);
        }
    }
}
