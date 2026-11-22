using System.Collections.Generic;
using System.Linq;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Core.Franchises;
using NzbDrone.Core.MetadataSource.AniDb;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.Test.ParserTests
{
    [TestFixture]
    public class FranchiseEpisodeResolverFixture : CoreTest<FranchiseEpisodeResolver>
    {
        private readonly List<Series> _library = new();
        private readonly Dictionary<int, List<Episode>> _episodes = new();
        private Series _s1;
        private Series _s2;
        private Series _part2;

        [SetUp]
        public void Setup()
        {
            _library.Clear();
            _episodes.Clear();

            _s1 = GivenEntry(1, 12, 0, 1, 0);
            _s2 = GivenEntry(2, 12, 12, 2, 0);
            _part2 = GivenEntry(3, 12, 24, 2, 12);

            // Special S1 of entry 1, "Episode 12.5"
            _episodes[1].Add(new Episode { Id = 1099, SeriesId = 1, SeasonNumber = 0, EpisodeNumber = 1, EpisodeType = AniDbEpisodeType.Special, FractionalNumber = 12.5m });

            Mocker.GetMock<ISeriesService>()
                  .Setup(s => s.FindByFranchiseId(1))
                  .Returns(() => _library.ToList());

            Mocker.GetMock<IEpisodeService>()
                  .Setup(e => e.GetEpisodeBySeries(It.IsAny<int>()))
                  .Returns<int>(id => _episodes[id]);

            Mocker.GetMock<IEpisodeService>()
                  .Setup(e => e.FindEpisode(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>()))
                  .Returns<int, int, int>((sid, season, number) => _episodes[sid].FirstOrDefault(e => e.SeasonNumber == season && e.EpisodeNumber == number));

            GivenChain(new MainStoryEntry(1, 1, 12, 0), new MainStoryEntry(2, 2, 12, 12), new MainStoryEntry(3, 3, 12, 24));

            Mocker.GetMock<IAniDbTitlesService>()
                  .Setup(t => t.GetTitles(2))
                  .Returns(new List<AniDbTitle> { new() { AniDbId = 2, Title = "Title Season 2", Type = "main" } });
        }

        // tvdbSeason / tvdbOffset: AniDB episode n is TVDB (tvdbSeason, n + tvdbOffset); tvdbSeason 0 = unmapped
        private Series GivenEntry(int id, int count, int absoluteOffset, int tvdbSeason, int tvdbOffset)
        {
            var series = new Series { Id = id, AniDbId = id, FranchiseId = 1, Title = $"Entry {id}" };

            _library.Add(series);
            _episodes[id] = Enumerable.Range(1, count)
                                      .Select(n => new Episode
                                      {
                                          Id = (id * 1000) + n,
                                          SeriesId = id,
                                          SeasonNumber = 1,
                                          EpisodeNumber = n,
                                          AbsoluteEpisodeNumber = absoluteOffset + n,
                                          EpisodeType = AniDbEpisodeType.Regular,
                                          TvdbSeasonNumber = tvdbSeason > 0 ? tvdbSeason : null,
                                          TvdbEpisodeNumber = tvdbSeason > 0 ? n + tvdbOffset : null
                                      })
                                      .ToList();

            return series;
        }

        private void GivenChain(params MainStoryEntry[] chain)
        {
            Mocker.GetMock<IAnimeTitleIndex>()
                  .Setup(i => i.GetMainStoryChain(1))
                  .Returns(chain.ToList());
        }

        private static ParsedEpisodeInfo Absolute(params int[] numbers) => new() { SeasonNumbers = [0], AbsoluteEpisodeNumbers = numbers };

        private static ParsedEpisodeInfo SeasonEpisode(int season, params int[] numbers) => new() { SeasonNumbers = [season], EpisodeNumbers = numbers };

        [Test]
        public void should_resolve_per_entry_number()
        {
            var result = Subject.Resolve(_s2, Absolute(5));

            result.Entry.Should().Be(_s2);
            result.Episodes.Select(e => e.Id).Should().Equal(2005);
        }

        [Test]
        public void should_resolve_absolute_13_to_s2_episode_1()
        {
            var result = Subject.Resolve(_s1, Absolute(13));

            result.Entry.Should().Be(_s2);
            result.Episodes.Select(e => e.Id).Should().Equal(2001);
        }

        [Test]
        public void should_resolve_tvdb_s02e13_to_part2_episode_1()
        {
            var result = Subject.Resolve(_s1, SeasonEpisode(2, 13));

            result.Entry.Should().Be(_part2);
            result.Episodes.Select(e => e.Id).Should().Equal(3001);
        }

        [Test]
        public void should_resolve_per_cour_s02e05_when_no_mapping()
        {
            foreach (var episode in _episodes.Values.SelectMany(e => e))
            {
                episode.TvdbSeasonNumber = null;
                episode.TvdbEpisodeNumber = null;
            }

            var result = Subject.Resolve(_s1, SeasonEpisode(2, 5));

            result.Entry.Should().Be(_s2);
            result.Episodes.Select(e => e.Id).Should().Equal(2005);
        }

        [Test]
        public void should_resolve_fractional_12_5_to_special()
        {
            var info = new ParsedEpisodeInfo { SeasonNumbers = [0], Special = true, SpecialAbsoluteEpisodeNumbers = [12.5m] };

            var result = Subject.Resolve(_s1, info);

            result.Entry.Should().Be(_s1);
            result.Episodes.Select(e => e.Id).Should().Equal(1099);
        }

        [Test]
        public void should_pick_entry_with_most_episodes_for_cross_entry_batch()
        {
            var result = Subject.Resolve(_s1, Absolute(11, 12, 13, 14, 15, 16));

            result.Entry.Should().Be(_s2);
            result.Episodes.Should().HaveCount(4);
            result.Episodes.Should().OnlyContain(e => e.SeriesId == 2);
        }

        [Test]
        public void should_not_map_absolute_beyond_entry_when_sibling_missing()
        {
            _library.RemoveAll(s => s.Id != 1);
            GivenChain(new MainStoryEntry(1, 1, 12, 0), new MainStoryEntry(2, null, 12, 12));

            var result = Subject.Resolve(_s1, Absolute(14));

            result.Episodes.Should().BeEmpty();
            result.MissingSiblingAniDbId.Should().Be(2);
            result.MissingSiblingMessage.Should().Be("Entry not in library: Title Season 2 (AniDB 2)");
        }

        [Test]
        public void should_not_map_season_episode_beyond_entry_when_sibling_missing()
        {
            _library.RemoveAll(s => s.Id != 1);
            GivenChain(new MainStoryEntry(1, 1, 12, 0), new MainStoryEntry(2, null, 12, 12));

            var result = Subject.Resolve(_s1, SeasonEpisode(2, 2));

            result.Episodes.Should().BeEmpty();
            result.MissingSiblingAniDbId.Should().Be(2);
        }

        [Test]
        public void should_only_return_matched_entry_episodes_when_restricted()
        {
            var result = Subject.Resolve(_s1, Absolute(14), true);

            result.Episodes.Should().BeEmpty();
            result.MissingSiblingAniDbId.Should().BeNull();
        }

        [Test]
        public void should_find_special_by_anidb_address_in_matched_entry()
        {
            var info = new ParsedEpisodeInfo { SeasonNumbers = [0], EpisodeNumbers = [1], Special = true };

            var result = Subject.Resolve(_s1, info);

            result.Episodes.Select(e => e.Id).Should().Equal(1099);
        }

        [Test]
        public void should_return_nothing_for_season_extra()
        {
            var info = new ParsedEpisodeInfo { SeasonNumbers = [1], FullSeason = true, IsSeasonExtra = true };

            Subject.Resolve(_s1, info).Episodes.Should().BeEmpty();
        }

        [Test]
        public void should_resolve_without_chain_inside_matched_entry()
        {
            Mocker.GetMock<IAnimeTitleIndex>().Setup(i => i.GetMainStoryChain(1)).Returns((List<MainStoryEntry>)null);

            Subject.Resolve(_s1, Absolute(5)).Episodes.Should().ContainSingle();
            Subject.Resolve(_s1, Absolute(14)).Episodes.Should().BeEmpty();
        }

        [Test]
        public void should_not_depend_on_stored_absolute_numbers()
        {
            foreach (var episode in _episodes.Values.SelectMany(e => e))
            {
                episode.AbsoluteEpisodeNumber = 999;
            }

            Subject.Resolve(_s1, Absolute(13)).Episodes.Select(e => e.Id).Should().Equal(2001);
        }

        [Test]
        public void should_use_absolute_offset_override_of_owner()
        {
            _s2.AbsoluteOffsetOverride = 20;

            Subject.Resolve(_s1, Absolute(21)).Episodes.Select(e => e.Id).Should().Equal(2001);
            Subject.Resolve(_s1, Absolute(13)).Episodes.Should().BeEmpty();
        }

        [Test]
        public void should_resolve_season_pack_to_nth_main_story_entry()
        {
            var info = new ParsedEpisodeInfo { SeasonNumbers = [2], FullSeason = true };

            var result = Subject.Resolve(_s1, info);

            result.Entry.Should().Be(_s2);
            result.Episodes.Should().HaveCount(12);
            result.Episodes.Should().OnlyContain(e => e.SeriesId == 2);
        }

        [Test]
        public void should_reject_season_pack_when_nth_entry_is_missing()
        {
            _library.RemoveAll(s => s.Id != 1);
            GivenChain(new MainStoryEntry(1, 1, 12, 0), new MainStoryEntry(2, null, 12, 12));

            var result = Subject.Resolve(_s1, new ParsedEpisodeInfo { SeasonNumbers = [2], FullSeason = true });

            result.Episodes.Should().BeEmpty();
            result.MissingSiblingAniDbId.Should().Be(2);
        }
    }
}
