using System.Collections.Generic;
using System.Linq;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Core.Franchises;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Core.Tv;
using NzbDrone.Core.Tv.Events;

namespace NzbDrone.Core.Test.TvTests
{
    [TestFixture]
    public class AbsoluteNumberingServiceFixture : CoreTest<AbsoluteNumberingService>
    {
        private readonly List<Series> _library = new List<Series>();
        private readonly Dictionary<int, List<Episode>> _episodes = new Dictionary<int, List<Episode>>();

        [SetUp]
        public void Setup()
        {
            _library.Clear();
            _episodes.Clear();

            Mocker.GetMock<ISeriesService>()
                  .Setup(s => s.FindByFranchiseId(1))
                  .Returns(() => _library.ToList());

            Mocker.GetMock<ISeriesService>()
                  .Setup(s => s.UpdateSeries(It.IsAny<Series>(), It.IsAny<bool>(), It.IsAny<bool>()))
                  .Returns<Series, bool, bool>((s, _, _) => s);

            Mocker.GetMock<IEpisodeService>()
                  .Setup(e => e.GetEpisodeBySeries(It.IsAny<int>()))
                  .Returns<int>(id => _episodes[id]);
        }

        private Series GivenEntry(int id, int regularEpisodes)
        {
            var series = new Series { Id = id, AniDbId = id, FranchiseId = 1 };

            _library.Add(series);
            _episodes[id] = Enumerable.Range(1, regularEpisodes)
                                      .Select(n => new Episode { Id = (id * 1000) + n, SeriesId = id, SeasonNumber = 1, EpisodeNumber = n, EpisodeType = AniDbEpisodeType.Regular })
                                      .ToList();

            return series;
        }

        private void GivenChain(params MainStoryEntry[] chain)
        {
            Mocker.GetMock<IFranchiseService>()
                  .Setup(f => f.GetMainStoryChain(1))
                  .Returns(chain.ToList());
        }

        [Test]
        public void should_set_offset_from_main_chain_and_renumber_episodes()
        {
            var s1 = GivenEntry(1, 12);
            var s2 = GivenEntry(2, 12);
            GivenChain(new MainStoryEntry(1, 1, 12, 0), new MainStoryEntry(2, 2, 12, 12));

            Subject.Recompute(1);

            s1.AbsoluteOffset.Should().Be(0);
            s2.AbsoluteOffset.Should().Be(12);
            _episodes[1].Select(e => e.AbsoluteEpisodeNumber).Should().Equal(Enumerable.Range(1, 12).Cast<int?>());
            _episodes[2].First().AbsoluteEpisodeNumber.Should().Be(13);
            _episodes[2].Last().AbsoluteEpisodeNumber.Should().Be(24);

            Mocker.GetMock<ISeriesService>().Verify(s => s.UpdateSeries(s2, false, false), Times.Once());
            Mocker.GetMock<ISeriesService>().Verify(s => s.UpdateSeries(s1, It.IsAny<bool>(), It.IsAny<bool>()), Times.Never());
            Mocker.GetMock<IEpisodeService>().Verify(e => e.UpdateMany(It.Is<List<Episode>>(l => l.Count == 12 && l.All(x => x.SeriesId == 2))), Times.Once());
        }

        [Test]
        public void should_offset_by_chain_entries_missing_from_library()
        {
            var s2 = GivenEntry(2, 12);
            GivenChain(new MainStoryEntry(1, null, 12, 0), new MainStoryEntry(2, 2, 12, 12));

            Subject.Recompute(1);

            s2.AbsoluteOffset.Should().Be(12);
            _episodes[2].First().AbsoluteEpisodeNumber.Should().Be(13);
        }

        [Test]
        public void should_use_override()
        {
            GivenEntry(1, 12);
            var s2 = GivenEntry(2, 12);
            s2.AbsoluteOffsetOverride = 100;
            GivenChain(new MainStoryEntry(1, 1, 12, 0), new MainStoryEntry(2, 2, 12, 12));

            Subject.Recompute(1);

            s2.AbsoluteOffset.Should().Be(12);
            _episodes[2].First().AbsoluteEpisodeNumber.Should().Be(101);
        }

        [Test]
        public void should_give_side_entries_offset_zero()
        {
            GivenEntry(1, 12);
            var side = GivenEntry(3, 2);
            side.AbsoluteOffset = 5;
            GivenChain(new MainStoryEntry(1, 1, 12, 0));

            Subject.Recompute(1);

            side.AbsoluteOffset.Should().Be(0);
            _episodes[3].Select(e => e.AbsoluteEpisodeNumber).Should().Equal(1, 2);
        }

        [Test]
        public void should_only_number_regular_episodes()
        {
            GivenEntry(1, 2);
            _episodes[1].Add(new Episode { Id = 99, SeriesId = 1, SeasonNumber = 0, EpisodeNumber = 1, EpisodeType = AniDbEpisodeType.Special });
            GivenChain(new MainStoryEntry(1, 1, 2, 0));

            Subject.Recompute(1);

            _episodes[1].Last().AbsoluteEpisodeNumber.Should().BeNull();
        }

        [Test]
        public void should_not_persist_when_nothing_changed()
        {
            GivenEntry(1, 2);
            GivenChain(new MainStoryEntry(1, 1, 2, 0));
            Subject.Recompute(1);
            Mocker.GetMock<IEpisodeService>().Invocations.Clear();
            Mocker.GetMock<ISeriesService>().Invocations.Clear();

            Subject.Recompute(1);

            Mocker.GetMock<IEpisodeService>().Verify(e => e.UpdateMany(It.IsAny<List<Episode>>()), Times.Never());
            Mocker.GetMock<ISeriesService>().Verify(s => s.UpdateSeries(It.IsAny<Series>(), It.IsAny<bool>(), It.IsAny<bool>()), Times.Never());
        }

        [Test]
        public void should_recompute_when_override_changed()
        {
            var edited = GivenEntry(1, 2);
            GivenChain(new MainStoryEntry(1, 1, 2, 0));
            var old = new Series { Id = 1, FranchiseId = 1, AbsoluteOffsetOverride = null };
            edited.AbsoluteOffsetOverride = 10;

            Subject.Handle(new SeriesEditedEvent(edited, old));

            _episodes[1].First().AbsoluteEpisodeNumber.Should().Be(11);
        }

        [Test]
        public void should_not_recompute_when_override_unchanged()
        {
            var edited = GivenEntry(1, 2);
            var old = new Series { Id = 1, FranchiseId = 1, AbsoluteOffsetOverride = null };

            Subject.Handle(new SeriesEditedEvent(edited, old));

            Mocker.GetMock<IFranchiseService>().Verify(f => f.GetMainStoryChain(It.IsAny<int>()), Times.Never());
        }
    }
}
