using System.Collections.Generic;
using System.IO;
using System.Linq;
using FluentAssertions;
using FluentValidation;
using Moq;
using NUnit.Framework;
using NzbDrone.Core.CustomFormats;
using NzbDrone.Core.Franchises;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.Organizer;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Qualities;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.Test.OrganizerTests.FileNameBuilderTests
{
    [TestFixture]
    public class AnimeTokensFixture : CoreTest<FileNameBuilder>
    {
        private Series _series;
        private Episode _episode;
        private EpisodeFile _episodeFile;
        private NamingConfig _namingConfig;

        [SetUp]
        public void Setup()
        {
            _series = new Series
            {
                Title = "Ore no Imouto ga Konna ni Kawaii Wake ga Nai",
                TitleRomaji = "Ore no Imouto ga Konna ni Kawaii Wake ga Nai",
                TitleEnglish = "Oreimo",
                TitleNative = "俺の妹がこんなに可愛いわけがない",
                AniDbId = 7525,
                FranchiseId = 5,
                Year = 2010,
                Seasons = new List<Season>()
            };

            _episode = new Episode
            {
                Title = "There's No Way My Little Sister Can Be This Cute",
                SeasonNumber = 1,
                EpisodeNumber = 3,
                AbsoluteEpisodeNumber = 3,
                AniDbEpisodeId = 126579,
                AniDbEpisodeNumber = "3",
                EpisodeType = AniDbEpisodeType.Regular,
                TmdbSeasonNumber = 1,
                TmdbEpisodeNumber = 3,
                TvdbSeasonNumber = 2,
                TvdbEpisodeNumber = 5
            };

            _episodeFile = new EpisodeFile
            {
                Quality = new QualityModel(Quality.WEBDL1080p),
                ReleaseGroup = "SubsPlease",
                ReleaseHash = "ABCD1234",
                ReleaseAttributes = ReleaseAttribute.DualAudio | ReleaseAttribute.AssSubs | ReleaseAttribute.MultiSubs
            };

            _namingConfig = NamingConfig.Default;
            _namingConfig.RenameEpisodes = true;

            Mocker.GetMock<INamingConfigService>()
                  .Setup(c => c.GetConfig()).Returns(_namingConfig);

            Mocker.GetMock<IFranchiseRepository>()
                  .Setup(f => f.Find(5)).Returns(new Franchise { Title = "Oreimo" });

            Mocker.GetMock<IQualityDefinitionService>()
                  .Setup(v => v.Get(It.IsAny<Quality>()))
                  .Returns<Quality>(v => Quality.DefaultQualityDefinitions.First(c => c.Quality == v));

            Mocker.GetMock<ICustomFormatService>()
                  .Setup(v => v.All())
                  .Returns(new List<CustomFormat>());
        }

        private string Build(params Episode[] episodes)
        {
            return Subject.BuildFileName(episodes.ToList(), _series, _episodeFile);
        }

        [Test]
        public void should_build_default_format()
        {
            _series.TitleEnglish = "Oreimo";
            _series.Title = "Oreimo";

            Build(_episode)
                .Should().Be("Oreimo - S01E03 - There's No Way My Little Sister Can Be This Cute [WEBDL-1080p][Dual Audio][SubsPlease]");
        }

        [TestCase("{AniDB Id}", "7525")]
        [TestCase("{AniDB Episode Id}", "126579")]
        [TestCase("{AniDB Episode}", "3")]
        [TestCase("{Episode Type}", "Regular")]
        [TestCase("{Entry Title}", "Ore no Imouto ga Konna ni Kawaii Wake ga Nai")]
        [TestCase("{Title Romaji}", "Ore no Imouto ga Konna ni Kawaii Wake ga Nai")]
        [TestCase("{Title English}", "Oreimo")]
        [TestCase("{Title Native}", "俺の妹がこんなに可愛いわけがない")]
        [TestCase("{Franchise Title}", "Oreimo")]
        [TestCase("{Year}", "2010")]
        [TestCase("{Tvdb Season}", "2")]
        [TestCase("{Tvdb Episode:00}", "05")]
        [TestCase("{Tmdb Season:00}", "01")]
        [TestCase("{Tmdb Episode}", "3")]
        [TestCase("{Output Season:00}", "01")]
        [TestCase("{Output Episode:00}", "03")]
        [TestCase("{CRC32}", "ABCD1234")]
        [TestCase("{Audio Info}", "Dual Audio")]
        [TestCase("{Subtitle Info}", "ASS Multi-Subs")]
        public void should_replace_anime_token(string format, string expected)
        {
            _namingConfig.EpisodeFormat = format;

            Build(_episode).Should().Be(expected);
        }

        [Test]
        public void should_replace_version_with_v_prefix_for_revisions()
        {
            _namingConfig.EpisodeFormat = "{Version}";
            _episodeFile.Quality.Revision.Version = 2;

            Build(_episode).Should().Be("v2");
        }

        [Test]
        public void should_replace_version_with_empty_for_first_release()
        {
            _namingConfig.EpisodeFormat = "{Version}";

            Build(_episode).Should().BeEmpty();
        }

        [TestCase(OutputNumbering.Tmdb, "S02E01")]
        [TestCase(OutputNumbering.Tvdb, "S03E07")]
        [TestCase(OutputNumbering.AniDb, "S01E13")]
        public void should_render_output_numbering(OutputNumbering numbering, string expected)
        {
            _namingConfig.OutputNumbering = numbering;
            _namingConfig.EpisodeFormat = "S{Output Season:00}E{Output Episode:00}";
            _episode.SeasonNumber = 1;
            _episode.EpisodeNumber = 13;
            _episode.TmdbSeasonNumber = 2;
            _episode.TmdbEpisodeNumber = 1;
            _episode.TvdbSeasonNumber = 3;
            _episode.TvdbEpisodeNumber = 7;

            Build(_episode).Should().Be(expected);
        }

        [Test]
        public void should_fall_back_to_anidb_addressing_for_unmapped_special()
        {
            _namingConfig.OutputNumbering = OutputNumbering.Tmdb;
            _namingConfig.EpisodeFormat = "S{Output Season:00}E{Output Episode:00}";
            _episode.SeasonNumber = 0;
            _episode.EpisodeNumber = 1;
            _episode.TmdbSeasonNumber = null;
            _episode.TmdbEpisodeNumber = null;

            Build(_episode).Should().Be("S00E01");
        }

        [Test]
        public void should_range_multi_episode_by_output_numbers()
        {
            _namingConfig.EpisodeFormat = "S{Output Season:00}E{Output Episode:00}";
            _namingConfig.MultiEpisodeStyle = MultiEpisodeStyle.PrefixedRange;

            var second = new Episode { SeasonNumber = 1, EpisodeNumber = 4, TmdbSeasonNumber = 1, TmdbEpisodeNumber = 4, Title = "Second" };

            Build(_episode, second).Should().Be("S01E03-E04");
        }

        [Test]
        public void should_use_series_title_when_series_has_no_franchise()
        {
            _series.FranchiseId = 0;
            _namingConfig.EpisodeFormat = "{Franchise Title}";

            Build(_episode).Should().Be(_series.Title);
        }

        [Test]
        public void should_use_output_season_for_season_folder()
        {
            _series.Path = Path.Combine("media", "Oreimo");
            _series.SeasonFolder = true;
            _namingConfig.EpisodeFormat = "{Entry Title}";
            _episode.TmdbSeasonNumber = 2;

            Subject.BuildFilePath(new List<Episode> { _episode }, _series, _episodeFile, ".mkv")
                   .Should().Be(Path.Combine("media", "Oreimo", "Season 02", _series.Title + ".mkv"));
        }

        [TestCase("S{Output Season:00}E{Output Episode:00}", true)]
        [TestCase("{Series Title} {Output Episode}", true)]
        [TestCase("{Series Title} {absolute:00}", true)]
        [TestCase("{Series Title} {AniDB Episode}", true)]
        [TestCase("{Original Title}", true)]
        [TestCase("{Series Title}", false)]
        [TestCase("{Entry Title} - {Episode Title}", false)]
        public void should_validate_episode_format(string format, bool valid)
        {
            var validator = new InlineValidator<NamingConfig>();
            validator.RuleFor(c => c.EpisodeFormat).ValidEpisodeFormat();

            validator.Validate(new NamingConfig { EpisodeFormat = format }).IsValid.Should().Be(valid);
        }

        [TestCase("{Franchise Title}", true)]
        [TestCase("{Entry Title}", false)]
        public void should_require_franchise_title_in_franchise_folder_format(string format, bool valid)
        {
            var validator = new InlineValidator<NamingConfig>();
            validator.RuleFor(c => c.FranchiseFolderFormat).ValidFranchiseFolderFormat();

            validator.Validate(new NamingConfig { FranchiseFolderFormat = format }).IsValid.Should().Be(valid);
        }

        [Test]
        public void should_build_entry_unmapped_and_movie_folders_from_defaults()
        {
            Subject.GetFranchiseFolder(_series).Should().Be("Oreimo");
            Subject.GetEntryFolder(_series).Should().Be("Ore no Imouto ga Konna ni Kawaii Wake ga Nai [anidb-7525]");
            Subject.GetUnmappedFolder(_series).Should().Be("Ore no Imouto ga Konna ni Kawaii Wake ga Nai");
            Subject.GetMovieName(_series).Should().Be("Ore no Imouto ga Konna ni Kawaii Wake ga Nai (2010)");
        }
    }
}
