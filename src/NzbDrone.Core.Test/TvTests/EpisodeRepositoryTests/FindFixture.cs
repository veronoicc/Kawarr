using FizzWare.NBuilder;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.Test.TvTests.EpisodeRepositoryTests
{
    [TestFixture]
    public class FindFixture : DbTest<EpisodeRepository, Episode>
    {
        [Test]
        public void should_not_throw_when_two_episodes_share_an_anidb_address()
        {
            var series = Db.Insert(Builder<Series>.CreateNew().With(s => s.Id = 0).Build());

            // One Piece: P101 and O1 are both (0, 401)
            var first = Db.Insert(NewEpisode(series.Id, 0, 401, "P101"));

            Db.Insert(NewEpisode(series.Id, 0, 401, "O1"));

            Subject.Find(series.Id, 0, 401).Id.Should().Be(first.Id);
        }

        private static Episode NewEpisode(int seriesId, int season, int number, string epno)
        {
            return Builder<Episode>.CreateNew()
                                   .With(e => e.Id = 0)
                                   .With(e => e.SeriesId = seriesId)
                                   .With(e => e.SeasonNumber = season)
                                   .With(e => e.EpisodeNumber = number)
                                   .With(e => e.AniDbEpisodeNumber = epno)
                                   .With(e => e.EpisodeType = AniDbEpisodeType.Other)
                                   .Build();
        }
    }
}
