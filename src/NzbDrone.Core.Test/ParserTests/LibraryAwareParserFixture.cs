using System.Collections.Generic;
using System.Linq;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Core.Franchises;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.Test.ParserTests
{
    [TestFixture]
    public class LibraryAwareParserFixture : CoreTest<LibraryAwareParser>
    {
        private const string OreimoTitle = "Ore no Imouto ga Konna ni Kawaii Wake ga Nai";
        private const string KaguyaTitle = "Kaguya-sama wa Kokurasetai";
        private const string KaguyaSecondTitle = "Kaguya-sama wa Kokurasetai: Ultra Romantic";

        private List<Series> _library;

        [SetUp]
        public void Setup()
        {
            _library = new List<Series>
            {
                GivenSeries(1, "86"),
                GivenSeries(2, "Mob Psycho 100"),
                GivenSeries(3, "Steins;Gate 0"),
                GivenSeries(4, "Kaiju No. 8", "Kaiju 8-gou"),
                GivenSeries(5, "Oshi no Ko", "【推しの子】"),
                GivenSeries(6, "Re:Zero kara Hajimeru Isekai Seikatsu"),
                GivenSeries(7, "Sousou no Frieren", "Frieren: Beyond Journey's End"),
                GivenSeries(8, "Fate/stay night: Unlimited Blade Works"),
                GivenSeries(9, OreimoTitle, "Oreimo"),
                GivenSeries(31, KaguyaTitle, franchiseId: 31),
                GivenSeries(32, KaguyaSecondTitle, franchiseId: 31)
            };

            Mocker.GetMock<ISeriesService>().Setup(s => s.GetAllSeries()).Returns(() => _library);
            Mocker.GetMock<IFranchiseRepository>().Setup(f => f.All()).Returns(new List<Franchise>());
            Mocker.GetMock<IFranchiseService>()
                  .Setup(f => f.GetCachedMainStoryChain(31))
                  .Returns(new List<MainStoryEntry> { new(1031, 31, 12, 0), new(1032, 32, 12, 12) });

            Mocker.SetConstant<IAnimeTitleIndex>(Mocker.Resolve<AnimeTitleIndex>());
        }

        private static Series GivenSeries(int id, string title, string alias = null, int? franchiseId = null)
        {
            var titles = new List<AnimeTitle> { new() { Title = title, Language = "x-jat", Type = AnimeTitleType.Main } };

            if (alias != null)
            {
                titles.Add(new AnimeTitle { Title = alias, Language = "en", Type = AnimeTitleType.Official });
            }

            return new Series { Id = id, AniDbId = id, FranchiseId = franchiseId ?? id, Title = title, Titles = titles };
        }

        [TestCase("[SubsPlease] 86 - 05 (1080p) [ABCD1234].mkv", "86", 5)]
        [TestCase("[Erai-raws] Mob Psycho 100 - 03 [1080p].mkv", "Mob Psycho 100", 3)]
        [TestCase("[Group] Steins;Gate 0 - 07v2 [720p].mkv", "Steins;Gate 0", 7)]
        [TestCase("[Group] Kaiju No. 8 - 04 (1080p)", "Kaiju No. 8", 4)]
        [TestCase("[Group] 【推しの子】 - 11 [1080p]", "Oshi no Ko", 11)]
        [TestCase("[Group] Re:Zero kara Hajimeru Isekai Seikatsu - 51 [1080p]", "Re:Zero kara Hajimeru Isekai Seikatsu", 51)]
        [TestCase("[Group] Sousou no Frieren | Frieren: Beyond Journey's End - 05 [1080p]", "Sousou no Frieren", 5)]
        [TestCase("[Group] Fate/stay night: Unlimited Blade Works - 12 [BD 1080p]", "Fate/stay night: Unlimited Blade Works", 12)]
        [TestCase("Mob_Psycho_100_-_03_[1080p].mkv", "Mob Psycho 100", 3)]
        public void should_match_library_alias_and_read_episode(string title, string seriesTitle, int episode)
        {
            var result = Subject.ParseWithLibrary(title);

            result.Should().NotBeNull();
            result.SeriesTitle.Should().Be(seriesTitle);
            result.AbsoluteEpisodeNumbers.Should().Equal(episode);
            result.FullSeason.Should().BeFalse();
        }

        [Test]
        public void should_read_group_hash_and_version()
        {
            var result = Subject.ParseWithLibrary("[SubsPlease] Steins;Gate 0 - 07v2 (1080p) [ABCD1234].mkv");

            result.ReleaseGroup.Should().Be("SubsPlease");
            result.ReleaseHash.Should().Be("ABCD1234");
            result.Quality.Revision.Version.Should().Be(2);
        }

        [Test]
        public void should_match_extra_of_entry_through_second_title_without_episode()
        {
            var result = Subject.ParseWithLibrary("[scub22] Oreimo Animated Commentary (BD 1080p x264 Hi10P FLAC) | " + OreimoTitle + " Animated Commentary");

            result.Should().NotBeNull();
            result.SeriesTitle.Should().Be(OreimoTitle);
            result.IsSeasonExtra.Should().BeTrue();
            result.FullSeason.Should().BeFalse();
            result.EpisodeNumbers.Should().BeEmpty();
            result.AbsoluteEpisodeNumbers.Should().BeEmpty();
        }

        [Test]
        public void should_treat_scene_season_pack_with_alias_as_full_entry()
        {
            var result = Subject.ParseWithLibrary("Oreimo.S01.1080p.BluRay.x265.FLAC.2.0-GapMoe");

            result.Should().NotBeNull();
            result.SeriesTitle.Should().Be(OreimoTitle);
            result.FullSeason.Should().BeTrue();
            result.IsSeasonExtra.Should().BeFalse();
            result.SeasonNumbers.Should().Equal(1);
            result.AbsoluteEpisodeNumbers.Should().BeEmpty();
        }

        [Test]
        public void should_treat_title_with_only_metadata_as_full_entry()
        {
            var result = Subject.ParseWithLibrary("[Group] 86 [BD 1080p]");

            result.Should().NotBeNull();
            result.SeriesTitle.Should().Be("86");
            result.FullSeason.Should().BeTrue();
            result.AbsoluteEpisodeNumbers.Should().BeEmpty();
        }

        [Test]
        public void should_read_season_and_episode()
        {
            var result = Subject.ParseWithLibrary("[Group] Mob Psycho 100 S02E05 [1080p]");

            result.SeriesTitle.Should().Be("Mob Psycho 100");
            result.SeasonNumbers.Should().Equal(2);
            result.EpisodeNumbers.Should().Equal(5);
        }

        [Test]
        public void should_read_anidb_special_after_dash()
        {
            var result = Subject.ParseWithLibrary("[Group] " + OreimoTitle + " - S1 [BD 1080p]");

            result.SeriesTitle.Should().Be(OreimoTitle);
            result.Special.Should().BeTrue();
            result.SeasonNumbers.Should().Equal(0);
            result.EpisodeNumbers.Should().Equal(1);
        }

        [Test]
        public void should_read_fractional_episode_as_special()
        {
            var result = Subject.ParseWithLibrary("[Group] Mob Psycho 100 - 12.5 [1080p]");

            result.SpecialAbsoluteEpisodeNumbers.Should().Equal(12.5m);
            result.AbsoluteEpisodeNumbers.Should().BeEmpty();
            result.Special.Should().BeTrue();
        }

        [Test]
        public void should_read_absolute_range_and_batch_range()
        {
            Subject.ParseWithLibrary("[Group] Mob Psycho 100 - 01-12 [BD 1080p]").AbsoluteEpisodeNumbers.Should().Equal(Enumerable.Range(1, 12));
            Subject.ParseWithLibrary("[Group] Mob Psycho 100 (01-26) [BD 1080p]").AbsoluteEpisodeNumbers.Should().Equal(Enumerable.Range(1, 26));
            Subject.ParseWithLibrary("[Group] Mob Psycho 100 - 01~12 [BD 1080p]").AbsoluteEpisodeNumbers.Should().Equal(Enumerable.Range(1, 12));
        }

        [Test]
        public void should_read_multi_season_pack()
        {
            var result = Subject.ParseWithLibrary("[Group] Mob Psycho 100 S1-S2 [BD]");

            result.FullSeason.Should().BeTrue();
            result.SeasonNumbers.Should().Equal(1, 2);
        }

        [Test]
        public void should_expose_release_attributes_from_library_aware_parse()
        {
            var single = Subject.ParseWithLibrary("[Group] Mob Psycho 100 - 03 [BD 1080p Dual-Audio]");
            var multiSeason = Subject.ParseWithLibrary("[Group] Mob Psycho 100 S1-S2 [BD]");
            var wholeEntry = Subject.ParseWithLibrary("[Group] 86 [BD 1080p]");

            single.Attributes.Should().Be(ReleaseAttribute.DualAudio | ReleaseAttribute.Fansub | ReleaseAttribute.Softsubs);
            multiSeason.Attributes.HasFlag(ReleaseAttribute.Batch).Should().BeTrue();
            wholeEntry.Attributes.HasFlag(ReleaseAttribute.Batch).Should().BeTrue();
        }

        [Test]
        public void should_not_claim_a_longer_title_that_merely_starts_with_an_alias()
        {
            Subject.ParseWithLibrary("[Group] 86 Eighty Six - 05 [1080p]").Should().BeNull();
        }

        [Test]
        public void should_not_read_title_ending_in_number_as_episode()
        {
            Subject.ParseWithLibrary("[Group] Steins;Gate 0 2 - 05 [1080p]").Should().BeNull();
        }

        [Test]
        public void should_keep_alias_text_when_several_entries_share_it()
        {
            _library.Add(GivenSeries(10, "First Part", "Shared Alias", franchiseId: 10));
            _library.Add(GivenSeries(11, "Second Part", "Shared Alias", franchiseId: 10));

            var result = Subject.ParseWithLibrary("[Group] Shared Alias - 03 [1080p]");

            // two entries own the alias: the parser must not pick one, the alias text goes on to the ambiguity handling
            result.SeriesTitle.Should().Be("Shared Alias");
            result.AbsoluteEpisodeNumbers.Should().Equal(3);
        }

        [Test]
        public void should_resolve_second_season_indicator_to_next_main_story_entry()
        {
            var result = Subject.ParseWithLibrary("[Group] " + KaguyaTitle + " 2nd Season - 05 [1080p]");

            result.Should().NotBeNull();
            result.SeriesTitle.Should().Be(KaguyaSecondTitle);
            result.SeasonNumbers.Should().Equal(1);
            result.EpisodeNumbers.Should().Equal(5);
            result.AbsoluteEpisodeNumbers.Should().BeEmpty();
        }

        [Test]
        public void should_resolve_zoku_suffix_to_second_main_story_entry()
        {
            var result = Subject.ParseWithLibrary("[Group] " + KaguyaTitle + " Zoku - 03 [1080p]");

            result.Should().NotBeNull();
            result.SeriesTitle.Should().Be(KaguyaSecondTitle);
            result.EpisodeNumbers.Should().Equal(3);
        }

        [Test]
        public void should_keep_ordinal_season_when_indicator_target_is_not_in_library()
        {
            var result = Subject.ParseWithLibrary("[Group] " + OreimoTitle + " S02 [BD 1080p]");

            result.Should().NotBeNull();
            result.SeriesTitle.Should().NotBe(OreimoTitle);
            result.SeasonNumbers.Should().Equal(2);
            result.FullSeason.Should().BeTrue();
        }

        [Test]
        public void should_only_use_cached_franchise_data_while_parsing()
        {
            Subject.ParseWithLibrary("[Group] " + KaguyaTitle + " 2nd Season - 05 [1080p]");

            Mocker.GetMock<IFranchiseService>().Verify(f => f.GetMainStoryChain(It.IsAny<int>()), Times.Never());
            Mocker.GetMock<IFranchiseService>().Verify(f => f.GetCachedMainStoryChain(31), Times.Once());
        }

        [Test]
        public void should_resolve_zoku_prefix_to_second_main_story_entry()
        {
            var result = Subject.ParseWithLibrary("[Group] Zoku " + KaguyaTitle + " - 03 [1080p]");

            result.Should().NotBeNull();
            result.SeriesTitle.Should().Be(KaguyaSecondTitle);
            result.EpisodeNumbers.Should().Equal(3);
        }

        [Test]
        public void should_resolve_final_season_indicator_to_last_main_story_entry()
        {
            var result = Subject.ParseWithLibrary("[Group] " + KaguyaTitle + " Kanketsu-hen - 02 [1080p]");

            result.Should().NotBeNull();
            result.SeriesTitle.Should().Be(KaguyaSecondTitle);
        }

        [Test]
        public void should_not_resolve_final_season_when_the_chain_is_unknown()
        {
            Mocker.GetMock<IFranchiseService>().Setup(f => f.GetCachedMainStoryChain(31)).Returns((List<MainStoryEntry>)null);

            var result = Subject.ParseWithLibrary("[Group] " + KaguyaTitle + " Kanketsu-hen - 02 [1080p]");

            // Not the last cached entry: the regex result stands, the library-aware parser gives up
            result.Should().BeNull();
        }

        [Test]
        public void should_not_map_season_indicator_onto_matched_entry_when_sibling_is_not_in_library()
        {
            Mocker.GetMock<IFranchiseService>()
                  .Setup(f => f.GetCachedMainStoryChain(31))
                  .Returns(new List<MainStoryEntry> { new(1031, 31, 12, 0), new(1032, null, 12, 12) });

            var result = Subject.ParseWithLibrary("[Group] " + KaguyaTitle + " 2nd Season - 05 [1080p]");

            result.Should().NotBeNull();
            result.SeriesTitle.Should().NotBe(KaguyaTitle);
            result.SeriesTitle.Should().NotBe(KaguyaSecondTitle);
        }

        [Test]
        public void should_return_null_for_numeric_title_not_in_library()
        {
            _library.Clear();
            Subject.ParseWithLibrary("[SubsPlease] 86 - 05 (1080p) [ABCD1234].mkv").Should().BeNull();

            // the regex fallback reads the number after the dash only, never 86
            var fallback = Parser.Parser.ParseTitle("[SubsPlease] 86 - 05 (1080p) [ABCD1234].mkv");

            fallback.AbsoluteEpisodeNumbers.Should().NotContain(86);
        }
    }
}
