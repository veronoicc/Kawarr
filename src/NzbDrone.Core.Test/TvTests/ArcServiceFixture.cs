using System.Collections.Generic;
using System.Linq;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.MetadataSource.Tmdb;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.Test.TvTests
{
    [TestFixture]
    public class ArcServiceFixture : CoreTest<ArcService>
    {
        private Series _series;
        private List<Arc> _stored;
        private List<Arc> _inserted;
        private List<Arc> _deleted;

        [SetUp]
        public void Setup()
        {
            _series = new Series { Id = 1, TmdbId = 5 };
            _stored = new List<Arc>();
            _inserted = new List<Arc>();
            _deleted = new List<Arc>();

            Mocker.GetMock<ISeriesService>().Setup(s => s.GetSeries(1)).Returns(_series);
            Mocker.GetMock<IArcRepository>().Setup(r => r.FindBySeriesId(1)).Returns(() => _stored.ToList());
            Mocker.GetMock<IArcRepository>().Setup(r => r.InsertMany(It.IsAny<IList<Arc>>())).Callback<IList<Arc>>(a => _inserted.AddRange(a));
            Mocker.GetMock<IArcRepository>().Setup(r => r.DeleteMany(It.IsAny<List<Arc>>())).Callback<List<Arc>>(a => _deleted.AddRange(a));
            Mocker.GetMock<IConfigService>().SetupGet(c => c.TmdbApiKey).Returns(string.Empty);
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

        [Test]
        public void should_group_by_tmdb_season()
        {
            GivenEpisodes(150);
            Mocker.GetMock<IConfigService>().SetupGet(c => c.TmdbApiKey).Returns("key");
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
            var manual = new Arc { Id = 1, SeriesId = 1, Name = "Mine", Source = ArcSource.Manual };
            var computed = new Arc { Id = 2, SeriesId = 1, Name = "Arc 1", Source = ArcSource.Tmdb };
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
        public void should_replace_manual_arcs()
        {
            GivenEpisodes(150);
            var old = new Arc { Id = 1, SeriesId = 1, Name = "Old", Source = ArcSource.Manual };
            _stored.Add(old);

            Subject.SetManualArcs(1, new List<Arc> { new Arc { Name = "New", Order = 1, StartEpisode = 1, EndEpisode = 50 } });

            _deleted.Should().Contain(old);
            _inserted.Should().ContainSingle().Which.Source.Should().Be(ArcSource.Manual);
        }
    }
}
