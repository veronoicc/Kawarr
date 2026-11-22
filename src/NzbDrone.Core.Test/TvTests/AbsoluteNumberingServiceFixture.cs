using System.Collections.Generic;
using System.Linq;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Core.Franchises;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Core.Tv;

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

        private Series GivenEntry(int id, int episodeCount, int regularEpisodes)
        {
            var series = new Series { Id = id, AniDbId = id, FranchiseId = 1, EpisodeCount = episodeCount };

            _library.Add(series);
            _episodes[id] = Enumerable.Range(1, regularEpisodes)
                                      .Select(n => new Episode { Id = (id * 1000) + n, SeriesId = id, SeasonNumber = 1, EpisodeNumber = n, EpisodeType = AniDbEpisodeType.Regular })
                                      .ToList();

            return series;
        }

        private void GivenChain(params Series[] chain)
        {
            Mocker.GetMock<IFranchiseService>()
                  .Setup(f => f.GetMainStoryChain(1))
                  .Returns(chain.ToList());
        }

        [Test]
        public void should_continue_numbering_across_main_chain()
        {
            var s1 = GivenEntry(1, 12, 12);
            var s2 = GivenEntry(2, 12, 12);
            GivenChain(s1, s2);

            Subject.Recompute(1);

            s1.AbsoluteOffset.Should().Be(0);
            s2.AbsoluteOffset.Should().Be(12);
            _episodes[1].Select(e => e.AbsoluteEpisodeNumber).Should().Equal(Enumerable.Range(1, 12).Cast<int?>());
            _episodes[2].First().AbsoluteEpisodeNumber.Should().Be(13);
            _episodes[2].Last().AbsoluteEpisodeNumber.Should().Be(24);
        }

        [Test]
        public void should_use_override()
        {
            var s1 = GivenEntry(1, 12, 12);
            var s2 = GivenEntry(2, 12, 12);
            s2.AbsoluteOffsetOverride = 100;
            GivenChain(s1, s2);

            Subject.Recompute(1);

            s2.AbsoluteOffset.Should().Be(12);
            _episodes[2].First().AbsoluteEpisodeNumber.Should().Be(101);
        }

        [Test]
        public void should_give_side_entries_offset_zero()
        {
            var s1 = GivenEntry(1, 12, 12);
            var side = GivenEntry(3, 2, 2);
            side.AbsoluteOffset = 5;
            GivenChain(s1);

            Subject.Recompute(1);

            side.AbsoluteOffset.Should().Be(0);
            _episodes[3].Select(e => e.AbsoluteEpisodeNumber).Should().Equal(1, 2);
        }

        [Test]
        public void should_use_highest_episode_when_count_unknown()
        {
            var s1 = GivenEntry(1, 0, 3);
            var s2 = GivenEntry(2, 0, 2);
            GivenChain(s1, s2);

            Subject.Recompute(1);

            s2.AbsoluteOffset.Should().Be(3);
            _episodes[2].First().AbsoluteEpisodeNumber.Should().Be(4);
        }

        [Test]
        public void should_only_number_regular_episodes()
        {
            var s1 = GivenEntry(1, 2, 2);
            _episodes[1].Add(new Episode { Id = 99, SeriesId = 1, SeasonNumber = 0, EpisodeNumber = 1, EpisodeType = AniDbEpisodeType.Special });
            GivenChain(s1);

            Subject.Recompute(1);

            _episodes[1].Last().AbsoluteEpisodeNumber.Should().BeNull();
        }
    }
}
