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
                Title = "Shingeki no Kyojin",
                TitleRomaji = "Shingeki no Kyojin",
                TitleEnglish = "Attack on Titan",
                TitleNative = "進撃の巨人",
                AniDbId = 9541,
                FranchiseId = 5,
                Year = 2013,
                Seasons = new List<Season>()
            };

            _episode = new Episode
            {
                Title = "A Dim Light in the Darkness of Despair: Humanity Rises Again (1)",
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
                  .Setup(f => f.Find(5)).Returns(new Franchise { Title = "Attack on Titan" });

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
            _series.TitleEnglish = "Attack on Titan";
            _series.Title = "Attack on Titan";

            Build(_episode)
                .Should().Be("Attack on Titan - S01E03 - A Dim Light in the Darkness of Despair - Humanity Rises Again (1) [WEBDL-1080p][Dual Audio][SubsPlease]");
        }

        [TestCase("{AniDB Id}", "9541")]
        [TestCase("{AniDB Episode Id}", "126579")]
        [TestCase("{AniDB Episode}", "3")]
        [TestCase("{Episode Type}", "Regular")]
        [TestCase("{Entry Title}", "Shingeki no Kyojin")]
        [TestCase("{Title Romaji}", "Shingeki no Kyojin")]
        [TestCase("{Title English}", "Attack on Titan")]
        [TestCase("{Title Native}", "進撃の巨人")]
        [TestCase("{Franchise Title}", "Attack on Titan")]
        [TestCase("{Year}", "2013")]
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
            _series.Path = Path.Combine("media", "Attack on Titan");
            _series.SeasonFolder = true;
            _namingConfig.EpisodeFormat = "{Entry Title}";
            _episode.TmdbSeasonNumber = 2;

            Subject.BuildFilePath(new List<Episode> { _episode }, _series, _episodeFile, ".mkv")
                   .Should().Be(Path.Combine("media", "Attack on Titan", "Season 02", _series.Title + ".mkv"));
        }

        [TestCase("S{Output Season:00}E{Output Episode:00}", true)]
        [TestCase("{Series Title} {Output Episode}", true)]
        [TestCase("{Series Title} {absolute:00}", true)]
        [TestCase("{Series Title} {AniDB Episode}", true)]
        [TestCase("{Original Title}", true)]
        [TestCase("{Series Title} S{season:00}E{episode:00}", false)]
        [TestCase("{Series Title} {episode}", false)]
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

        [TestCase("{Entry Title}", true)]
        [TestCase("Unmapped {AniDB Id}", true)]
        [TestCase("{Title English}", true)]
        [TestCase("Unmapped", false)]
        [TestCase("{Franchise Title}", false)]
        public void should_require_an_entry_identity_in_unmapped_folder_format(string format, bool valid)
        {
            var validator = new InlineValidator<NamingConfig>();
            validator.RuleFor(c => c.UnmappedFolderFormat).ValidUnmappedFolderFormat();

            validator.Validate(new NamingConfig { UnmappedFolderFormat = format }).IsValid.Should().Be(valid);
        }

        [Test]
        public void should_build_entry_unmapped_and_movie_folders_from_defaults()
        {
            Subject.GetFranchiseFolder(_series).Should().Be("Attack on Titan");
            Subject.GetEntryFolder(_series).Should().Be("Shingeki no Kyojin [anidb-9541]");
            Subject.GetUnmappedFolder(_series).Should().Be("Shingeki no Kyojin");
            Subject.GetMovieName(_series).Should().Be("Shingeki no Kyojin (2013)");
        }

        [Test]
        public void should_fall_back_to_entry_title_for_franchise_folder_when_franchise_is_missing()
        {
            Mocker.GetMock<IFranchiseRepository>().Setup(f => f.Find(5)).Returns((Franchise)null);

            Subject.GetFranchiseFolder(_series).Should().Be(_series.Title);
        }

        [Test]
        public void should_resolve_franchise_title_once_per_file_name()
        {
            _namingConfig.EpisodeFormat = "{Franchise Title} - {Franchise Title:5}";

            Build(_episode);

            Mocker.GetMock<IFranchiseRepository>().Verify(f => f.Find(5), Times.Once());
        }

        [Test]
        public void should_keep_anidb_numbers_for_season_and_episode_tokens_next_to_output_tokens()
        {
            _namingConfig.EpisodeFormat = "S{season:00}E{episode:00} S{Output Season:00}E{Output Episode:00}";
            _episode.SeasonNumber = 1;
            _episode.EpisodeNumber = 13;
            _episode.TmdbSeasonNumber = 2;
            _episode.TmdbEpisodeNumber = 1;

            Build(_episode).Should().Be("S01E13 S02E01");
        }

        [Test]
        public void should_keep_anidb_numbers_for_standalone_season_and_episode_tokens_with_output_numbering()
        {
            _namingConfig.EpisodeFormat = "{season}x{episode} {Output Season}x{Output Episode}";
            _episode.EpisodeNumber = 13;
            _episode.TmdbSeasonNumber = 2;
            _episode.TmdbEpisodeNumber = 1;

            Build(_episode).Should().Be("1x13 2x1");
        }

        [TestCase("jpn", "Japanese")]
        [TestCase("eng", "English Dub")]
        [TestCase("jpn/eng", "Dual Audio")]
        [TestCase("ja/en", "Dual Audio")]
        [TestCase("japanese/english", "Dual Audio")]
        [TestCase("jpn/eng/fre", "Multi Audio")]
        [TestCase("jpn/fre", "Multi Audio")]
        [TestCase("und", "")]
        public void should_derive_audio_info_from_mediainfo_languages(string languages, string expected)
        {
            _namingConfig.EpisodeFormat = "{Audio Info}";
            _episodeFile.ReleaseAttributes = ReleaseAttribute.None;
            _episodeFile.MediaInfo = new NzbDrone.Core.MediaFiles.MediaInfo.MediaInfoModel
            {
                AudioStreams = languages.Split('/').Select(l => new NzbDrone.Core.MediaFiles.MediaInfo.MediaInfoAudioStreamModel { Language = l }).ToList()
            };

            Build(_episode).Should().Be(expected);
        }

        [TestCase(ReleaseAttribute.SrtSubs, "SRT")]
        [TestCase(ReleaseAttribute.AssSubs, "ASS")]
        [TestCase(ReleaseAttribute.Hardsubs, "Hardsub")]
        [TestCase(ReleaseAttribute.SrtSubs | ReleaseAttribute.Hardsubs, "SRT Hardsub")]
        [TestCase(ReleaseAttribute.AssSubs | ReleaseAttribute.MultiSubs, "ASS Multi-Subs")]
        public void should_build_subtitle_info(ReleaseAttribute attributes, string expected)
        {
            _namingConfig.EpisodeFormat = "{Subtitle Info}";
            _episodeFile.ReleaseAttributes = attributes;

            Build(_episode).Should().Be(expected);
        }

        [TestCase(OutputNumbering.Tmdb, 2, "Season 02")]
        [TestCase(OutputNumbering.AniDb, 1, "Season 01")]
        public void should_return_the_season_used_for_season_folders(OutputNumbering numbering, int expected, string folder)
        {
            _namingConfig.OutputNumbering = numbering;
            _series.Path = Path.Combine("media", "Attack on Titan");
            _series.SeasonFolder = true;
            _episode.SeasonNumber = 1;
            _episode.TmdbSeasonNumber = 2;

            var episodes = new List<Episode> { _episode };

            Subject.GetOutputSeasonNumber(episodes).Should().Be(expected);
            Subject.BuildSeasonPath(_series, Subject.GetOutputSeasonNumber(episodes)).Should().EndWith(folder);
        }

        [Test]
        public void should_use_the_aniDb_season_when_season_folder_format_has_no_output_token()
        {
            _namingConfig.SeasonFolderFormat = "Season {season:00}";
            _episode.SeasonNumber = 1;
            _episode.TmdbSeasonNumber = 2;

            Subject.GetOutputSeasonNumber(new List<Episode> { _episode }).Should().Be(1);
        }

        [Test]
        public void should_render_attack_on_titan_samples_per_title_language()
        {
            Mocker.GetMock<NzbDrone.Core.Configuration.IConfigService>()
                  .Setup(c => c.TitleLanguage).Returns(NzbDrone.Core.Configuration.TitleLanguage.English);

            var samples = new FileNameSampleService(Subject, Mocker.GetMock<NzbDrone.Core.Configuration.IConfigService>().Object);

            samples.GetAnimeSample(_namingConfig).FileName
                   .Should().Be("Attack on Titan - S01E03 - A Dim Light in the Darkness of Despair - Humanity Rises Again (1) [WEBDL-1080p v2][Dual Audio][RlsGrp]");
            samples.GetAnimeMultiEpisodeSample(_namingConfig).FileName
                   .Should().Be("Attack on Titan - S01E03-E05 - A Dim Light in the Darkness of Despair - Humanity Rises Again + Night of the Graduation Ceremony - Humanity Rises Again + First Battle - Battle of Trost [WEBDL-1080p v2][Dual Audio][RlsGrp]");
            samples.GetAnimeSpecialSample(_namingConfig).FileName
                   .Should().Be("Attack on Titan - S00E01 - Chousadan - Sono Saki e [WEBDL-1080p v2][Dual Audio][RlsGrp]");
            samples.GetSeasonFolderSample(_namingConfig).Should().Be("Season 01");
            samples.GetEntryFolderSample(_namingConfig).Should().Be("Attack on Titan [anidb-9541]");

            Mocker.GetMock<NzbDrone.Core.Configuration.IConfigService>()
                  .Setup(c => c.TitleLanguage).Returns(NzbDrone.Core.Configuration.TitleLanguage.Romaji);

            samples.GetFranchiseFolderSample(_namingConfig).Should().Be("Shingeki no Kyojin");
        }
    }
}
