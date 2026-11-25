using System.Collections.Generic;
using System.Linq;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Http;
using NzbDrone.Core.MetadataSource.Mappings;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.MetadataSource.Mappings
{
    [TestFixture]
    public class AnimeListsEpisodeMapperFixture : CoreTest<AnimeMappingService>
    {
        private static AnimeListsEntry Entry(string defaultSeason = "1", int offset = 0, params AnimeListsMappingRange[] ranges)
        {
            return new AnimeListsEntry { DefaultTvdbSeason = defaultSeason, EpisodeOffset = offset, Mappings = ranges.ToList() };
        }

        private static AnimeListsMappingRange Range(int aniDbSeason, int tvdbSeason, params (int AniDb, int Target)[] pairs)
        {
            return new AnimeListsMappingRange { AniDbSeason = aniDbSeason, TvdbSeason = tvdbSeason, Explicit = pairs.ToDictionary(p => p.AniDb, p => p.Target) };
        }

        private static (int? Season, int? Episode) Pair(int? season, int? episode)
        {
            return (season, episode);
        }

        [Test]
        public void should_use_explicit_pair()
        {
            var entry = Entry("1", 0, Range(1, 2, (1, 5)));

            AnimeListsEpisodeMapper.MapToTvdb(entry, 1, 1).Should().Be(Pair(2, 5));
        }

        [Test]
        public void should_treat_zero_as_unmapped()
        {
            var entry = Entry("1", 0, Range(1, 2, (3, 0)));

            AnimeListsEpisodeMapper.MapToTvdb(entry, 1, 3).Should().Be(Pair(null, null));
        }

        [Test]
        public void should_take_first_of_plus_list()
        {
            // the XML parser keeps only the first of "a-b+c" (covered in AnimeMappingServiceFixture); the mapper reads the stored value
            var entry = Entry("1", 0, Range(1, 3, (4, 7)));

            AnimeListsEpisodeMapper.MapToTvdb(entry, 1, 4).Should().Be(Pair(3, 7));
        }

        [Test]
        public void should_use_range_offset()
        {
            var entry = Entry("1", 0, new AnimeListsMappingRange { AniDbSeason = 1, TvdbSeason = 2, Start = 13, End = 24, Offset = -12 });

            AnimeListsEpisodeMapper.MapToTvdb(entry, 1, 13).Should().Be(Pair(2, 1));
            AnimeListsEpisodeMapper.MapToTvdb(entry, 1, 24).Should().Be(Pair(2, 12));
            AnimeListsEpisodeMapper.MapToTvdb(entry, 1, 25).Should().Be(Pair(1, 25));
        }

        [Test]
        public void should_use_default_season_and_offset()
        {
            var entry = Entry("3", 12);

            AnimeListsEpisodeMapper.MapToTvdb(entry, 1, 2).Should().Be(Pair(3, 14));
        }

        [Test]
        public void should_map_absolute_default_to_season_one()
        {
            var entry = Entry("a", 0);

            AnimeListsEpisodeMapper.MapToTvdb(entry, 1, 700).Should().Be(Pair(1, 700));
        }

        [Test]
        public void should_leave_specials_unmapped_without_explicit_mapping()
        {
            var entry = Entry("2", 0);

            AnimeListsEpisodeMapper.MapToTvdb(entry, 0, 1).Should().Be(Pair(null, null));
            AnimeListsEpisodeMapper.MapToTmdb(entry, 0, 1).Should().Be(Pair(null, null));
        }

        [Test]
        public void should_map_tmdb_with_tmdbseason_and_offset()
        {
            var entry = new AnimeListsEntry { TmdbSeason = 4, TmdbOffset = 2 };

            AnimeListsEpisodeMapper.MapToTmdb(entry, 1, 3).Should().Be(Pair(4, 5));
        }

        [Test]
        public void should_map_tmdb_absolute_to_season_one()
        {
            var entry = new AnimeListsEntry { TmdbAbsolute = true };

            AnimeListsEpisodeMapper.MapToTmdb(entry, 1, 700).Should().Be(Pair(1, 700));
        }

        [Test]
        public void should_not_map_movies()
        {
            var entry = new AnimeListsEntry { IsMovie = true, DefaultTvdbSeason = "1", TmdbSeason = 1 };

            AnimeListsEpisodeMapper.MapToTvdb(entry, 1, 1).Should().Be(Pair(null, null));
            AnimeListsEpisodeMapper.MapToTmdb(entry, 1, 1).Should().Be(Pair(null, null));
        }

        [Test]
        public void should_map_fixture_entries()
        {
            List<AnimeIdMapping> mappings = null;

            Mocker.GetMock<IAnimeIdMappingRepository>()
                  .Setup(r => r.ReplaceAll(It.IsAny<IList<AnimeIdMapping>>()))
                  .Callback<IList<AnimeIdMapping>>(m => mappings = m.ToList());
            Mocker.GetMock<IAnimeIdMappingRepository>().Setup(r => r.HasItems()).Returns(true);

            var fribb = ReadAllText("Files/Fribb/sample.json");
            var animeLists = ReadAllText("Files/AnimeLists/anime-list-sample.xml");

            Mocker.GetMock<IHttpClient>()
                  .Setup(c => c.Execute(It.Is<HttpRequest>(r => r.Url.FullUri.Contains("anime-list-full.json"))))
                  .Returns<HttpRequest>(r => new HttpResponse(r, new HttpHeader(), fribb));
            Mocker.GetMock<IHttpClient>()
                  .Setup(c => c.Execute(It.Is<HttpRequest>(r => r.Url.FullUri.Contains("anime-list-master.xml"))))
                  .Returns<HttpRequest>(r => new HttpResponse(r, new HttpHeader(), animeLists));

            Subject.UpdateIfStale();

            var snk = mappings.Single(m => m.AniDbId == 9541).AnimeListsMapping;
            AnimeListsEpisodeMapper.MapToTvdb(snk, 1, 5).Should().Be(Pair(1, 5));
            AnimeListsEpisodeMapper.MapToTmdb(snk, 1, 5).Should().Be(Pair(1, 5));
            AnimeListsEpisodeMapper.MapToTvdb(snk, 0, 11).Should().Be(Pair(null, null));
            AnimeListsEpisodeMapper.MapToTvdb(snk, 0, 7).Should().Be(Pair(0, 8));

            var sequel = mappings.Single(m => m.AniDbId == 10944).AnimeListsMapping;
            AnimeListsEpisodeMapper.MapToTvdb(sequel, 1, 1).Should().Be(Pair(2, 1));
            AnimeListsEpisodeMapper.MapToTmdb(sequel, 1, 1).Should().Be(Pair(2, 1));
            AnimeListsEpisodeMapper.MapToTvdb(sequel, 0, 1).Should().Be(Pair(null, null));

            var synthetic = mappings.Single(m => m.AniDbId == 9999999).AnimeListsMapping;
            AnimeListsEpisodeMapper.MapToTvdb(synthetic, 0, 1).Should().Be(Pair(2, 14));
            AnimeListsEpisodeMapper.MapToTvdb(synthetic, 0, 4).Should().Be(Pair(0, 22));
            AnimeListsEpisodeMapper.MapToTvdb(synthetic, 0, 13).Should().Be(Pair(null, null));
        }
    }
}
