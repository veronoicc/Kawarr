using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.Test.TvTests
{
    [TestFixture]
    public class AniDbEpisodeNumberingFixture : CoreTest
    {
        [TestCase("12", 1, 1, 12)]
        [TestCase("S3", 2, 0, 3)]
        [TestCase("C2", 3, 0, 102)]
        [TestCase("T1", 4, 0, 201)]
        [TestCase("P1", 5, 0, 301)]
        [TestCase("O4", 6, 0, 404)]
        public void should_convert_epno_to_season_and_episode_and_back(string epno, int type, int season, int episode)
        {
            AniDbEpisodeNumbering.FromEpNo(epno, type).Should().Be((season, episode));
            AniDbEpisodeNumbering.ToEpNo(season, episode).Should().Be(epno);
        }

        [Test]
        public void should_document_known_collision_between_parody_101_and_other_1()
        {
            AniDbEpisodeNumbering.FromEpNo("P101", 5).Should().Be((0, 401));
            AniDbEpisodeNumbering.FromEpNo("O1", 6).Should().Be((0, 401));
        }
    }
}
