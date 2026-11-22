using System;
using System.Collections.Generic;
using System.Linq;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.MetadataSource.Mappings;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.MetadataSource.Mappings
{
    [TestFixture]
    public class AnimeIdMappingRepositoryFixture : DbTest<AnimeIdMappingRepository, AnimeIdMapping>
    {
        private static AnimeIdMapping Mapping(int aid, int? anilist = null, int? tvdb = null)
        {
            return new AnimeIdMapping
            {
                AniDbId = aid,
                AniListId = anilist,
                MalId = aid + 1,
                KitsuId = aid + 2,
                TvdbId = tvdb,
                TmdbTvId = 56353,
                ImdbId = "tt1751305",
                AnimeListsMapping = new AnimeListsEntry
                {
                    DefaultTvdbSeason = "1",
                    Mappings = new List<AnimeListsMappingRange>
                    {
                        new AnimeListsMappingRange { AniDbSeason = 0, TvdbSeason = 2, Explicit = new Dictionary<int, int> { { 1, 14 }, { 13, 0 } } },
                        new AnimeListsMappingRange { AniDbSeason = 1, TmdbSeason = 2, Start = 62, End = 77, Offset = -61 }
                    }
                }
            };
        }

        [Test]
        public void should_roundtrip_json_mapping_and_find_by_each_id()
        {
            Subject.ReplaceAll(new List<AnimeIdMapping> { Mapping(7525, 8769, 194961), Mapping(9134, 13659, 194961) });

            var found = Subject.FindByAniDbId(7525);

            found.AnimeListsMapping.DefaultTvdbSeason.Should().Be("1");
            found.AnimeListsMapping.Mappings[0].Explicit.Should().Equal(new Dictionary<int, int> { { 1, 14 }, { 13, 0 } });
            found.AnimeListsMapping.Mappings[1].Offset.Should().Be(-61);
            found.AnimeListsMapping.Mappings[1].Start.Should().Be(62);

            Subject.FindByAniListId(13659).AniDbId.Should().Be(9134);
            Subject.FindByMalId(7526).AniDbId.Should().Be(7525);
            Subject.FindByKitsuId(7527).AniDbId.Should().Be(7525);
            Subject.FindByTvdbId(194961).Should().HaveCount(2);
            Subject.FindByTmdbTvId(56353).Should().HaveCount(2);
            Subject.FindByImdbId("tt1751305").Should().NotBeNull();
        }

        [Test]
        public void should_replace_all_rows()
        {
            Subject.ReplaceAll(new List<AnimeIdMapping> { Mapping(1), Mapping(2) });
            Subject.ReplaceAll(new List<AnimeIdMapping> { Mapping(3) });

            AllStoredModels.Select(m => m.AniDbId).Should().Equal(3);
        }

        [Test]
        public void should_roll_back_replace_when_insert_fails()
        {
            Subject.ReplaceAll(new List<AnimeIdMapping> { Mapping(1), Mapping(2) });

            // duplicate AniDbId violates the unique index halfway through the batch
            Action act = () => Subject.ReplaceAll(new List<AnimeIdMapping> { Mapping(5), Mapping(5) });

            act.Should().Throw<Exception>();
            AllStoredModels.Select(m => m.AniDbId).Should().BeEquivalentTo(new[] { 1, 2 });
        }
    }
}
