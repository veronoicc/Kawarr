using System.Collections.Generic;
using System.IO;
using System.Linq;
using FizzWare.NBuilder;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Core.CustomFormats;
using NzbDrone.Core.Franchises;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.Organizer;
using NzbDrone.Core.Qualities;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Core.Tv;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.OrganizerTests
{
    [TestFixture]

    public class BuildFilePathFixture : CoreTest<FileNameBuilder>
    {
        private NamingConfig _namingConfig;

        [SetUp]
        public void Setup()
        {
            _namingConfig = NamingConfig.Default;
            _namingConfig.FolderGrouping = FolderGrouping.Entry;

            Mocker.GetMock<INamingConfigService>()
                  .Setup(c => c.GetConfig()).Returns(_namingConfig);
        }

        [Test]
        [TestCase("30 Rock - S01E05 - Episode Title", 1, true, "Season {season:00}", @"C:\Test\30 Rock\Season 01\30 Rock - S01E05 - Episode Title.mkv")]
        [TestCase("30 Rock - S01E05 - Episode Title", 1, true, "Season {season}", @"C:\Test\30 Rock\Season 1\30 Rock - S01E05 - Episode Title.mkv")]
        [TestCase("30 Rock - S01E05 - Episode Title", 1, false, "Season {season:00}", @"C:\Test\30 Rock\30 Rock - S01E05 - Episode Title.mkv")]
        [TestCase("30 Rock - S01E05 - Episode Title", 1, false, "Season {season}", @"C:\Test\30 Rock\30 Rock - S01E05 - Episode Title.mkv")]
        [TestCase("30 Rock - S01E05 - Episode Title", 1, true, "ReallyUglySeasonFolder {season}", @"C:\Test\30 Rock\ReallyUglySeasonFolder 1\30 Rock - S01E05 - Episode Title.mkv")]
        [TestCase("30 Rock - S00E05 - Episode Title", 0, true, "Season {season}", @"C:\Test\30 Rock\MySpecials\30 Rock - S00E05 - Episode Title.mkv")]
        public void CalculateFilePath_SeasonFolder_SingleNumber(string filename, int seasonNumber, bool useSeasonFolder, string seasonFolderFormat, string expectedPath)
        {
            var fakeEpisodes = Builder<Episode>.CreateListOfSize(1)
                .All()
                .With(s => s.Title = "Episode Title")
                .With(s => s.SeasonNumber = seasonNumber)
                .With(s => s.EpisodeNumber = 5)
                .Build().ToList();
            var fakeSeries = Builder<Series>.CreateNew()
                .With(s => s.Title = "30 Rock")
                .With(s => s.Path = @"C:\Test\30 Rock".AsOsAgnostic())
                .With(s => s.SeasonFolder = useSeasonFolder)
                .Build();
            var fakeEpisodeFile = Builder<EpisodeFile>.CreateNew()
                .With(s => s.SceneName = filename)
                .Build();

            _namingConfig.SeasonFolderFormat = seasonFolderFormat;
            _namingConfig.SpecialsFolderFormat = "MySpecials";

            Subject.BuildFilePath(fakeEpisodes, fakeSeries, fakeEpisodeFile, ".mkv").Should().Be(expectedPath.AsOsAgnostic());
        }

        [Test]
        public void should_clean_season_folder_when_it_contains_illegal_characters_in_series_title()
        {
            var filename = @"S01E05 - Episode Title";
            var seasonNumber = 1;
            var expectedPath = @"C:\Test\NCIS - Los Angeles\NCIS - Los Angeles Season 1\S01E05 - Episode Title.mkv";

            var fakeEpisodes = Builder<Episode>.CreateListOfSize(1)
                .All()
                .With(s => s.Title = "Episode Title")
                .With(s => s.SeasonNumber = seasonNumber)
                .With(s => s.EpisodeNumber = 5)
                .Build().ToList();
            var fakeSeries = Builder<Series>.CreateNew()
                .With(s => s.Title = "NCIS: Los Angeles")
                .With(s => s.Path = @"C:\Test\NCIS - Los Angeles".AsOsAgnostic())
                .With(s => s.SeasonFolder = true)
                .Build();
            var fakeEpisodeFile = Builder<EpisodeFile>.CreateNew()
                .With(s => s.SceneName = filename)
                .Build();

            _namingConfig.SeasonFolderFormat = "{Series Title} Season {season:0}";

            Subject.BuildFilePath(fakeEpisodes, fakeSeries, fakeEpisodeFile, ".mkv").Should().Be(expectedPath.AsOsAgnostic());
        }

        private Series GivenAttackOnTitanSequel()
        {
            _namingConfig.FolderGrouping = FolderGrouping.Franchise;
            _namingConfig.RenameEpisodes = true;

            Mocker.GetMock<IFranchiseRepository>()
                  .Setup(f => f.Find(5))
                  .Returns(new Franchise { Id = 5, Title = "Attack on Titan" });

            Mocker.GetMock<IQualityDefinitionService>()
                  .Setup(v => v.Get(It.IsAny<Quality>()))
                  .Returns<Quality>(v => Quality.DefaultQualityDefinitions.First(c => c.Quality == v));

            Mocker.GetMock<ICustomFormatService>()
                  .Setup(v => v.All())
                  .Returns(new List<CustomFormat>());

            return new Series
            {
                Title = "Shingeki no Kyojin Season 2.",
                AniDbId = 10944,
                FranchiseId = 5,
                Format = AnimeFormat.TvSeries,
                Year = 2013,
                Path = @"C:\Test\Attack on Titan".AsOsAgnostic(),
                SeasonFolder = true,
                Seasons = new List<Season>()
            };
        }

        private static Episode GivenEpisode(int? tmdbSeason, int? tmdbEpisode)
        {
            return new Episode
            {
                Title = "Episode Title",
                SeasonNumber = 1,
                EpisodeNumber = 1,
                AbsoluteEpisodeNumber = 13,
                EpisodeType = AniDbEpisodeType.Regular,
                TmdbSeasonNumber = tmdbSeason,
                TmdbEpisodeNumber = tmdbEpisode
            };
        }

        private static EpisodeFile GivenFile()
        {
            return new EpisodeFile { Quality = new QualityModel(Quality.WEBDL1080p), ReleaseGroup = "SubsPlease" };
        }

        [Test]
        public void should_put_mapped_entry_in_the_tmdb_season_folder_of_the_franchise()
        {
            var series = GivenAttackOnTitanSequel();

            var path = Subject.BuildFilePath(new List<Episode> { GivenEpisode(2, 1) }, series, GivenFile(), ".mkv");

            path.Should().StartWith(Path.Combine(@"C:\Test\Attack on Titan".AsOsAgnostic(), "Season 02", "Attack on Titan - S02E01 - Episode Title"));
        }

        [Test]
        public void should_put_unmapped_episode_in_the_unmapped_folder_of_the_franchise()
        {
            var series = GivenAttackOnTitanSequel();

            var path = Subject.BuildFilePath(new List<Episode> { GivenEpisode(null, null) }, series, GivenFile(), ".mkv");

            path.Should().StartWith(Path.Combine(@"C:\Test\Attack on Titan".AsOsAgnostic(), series.Title.TrimEnd('.'), "Season 01", "Attack on Titan - S01E01 - Episode Title"));
        }

        [Test]
        public void should_put_every_entry_in_its_own_subfolder_with_anidb_numbering_in_a_franchise()
        {
            var series = GivenAttackOnTitanSequel();
            _namingConfig.OutputNumbering = OutputNumbering.AniDb;

            // Mapped or not, AniDB numbering would make S01E01 of two entries collide in the shared folder
            Subject.BuildFilePath(new List<Episode> { GivenEpisode(2, 1) }, series, GivenFile(), ".mkv")
                   .Should().StartWith(Path.Combine(@"C:\Test\Attack on Titan".AsOsAgnostic(), series.Title.TrimEnd('.'), "Season 01", "Attack on Titan - S01E01"));
        }

        [Test]
        public void should_not_use_the_unmapped_folder_for_a_special_of_a_separate_folder_movie()
        {
            var series = GivenAttackOnTitanSequel();
            var movieRoot = @"C:\Test\Movies".AsOsAgnostic();

            series.Format = AnimeFormat.Movie;
            series.Path = Path.Combine(movieRoot, "Movie (2013)");
            _namingConfig.MovieRootFolder = movieRoot;
            _namingConfig.MovieLayout = MovieLayout.SeparateMovieFolder;

            var special = GivenEpisode(null, null);
            special.SeasonNumber = 0;
            special.EpisodeType = AniDbEpisodeType.Special;

            Subject.BuildEpisodeFolder(series, new List<Episode> { special })
                   .Should().Be(Path.Combine(series.Path, "Specials"));
        }

        [Test]
        public void should_make_the_unmapped_folder_unique_when_two_entries_of_the_franchise_render_the_same_name()
        {
            var series = GivenAttackOnTitanSequel();
            series.Id = 2;
            _namingConfig.OutputNumbering = OutputNumbering.AniDb;
            _namingConfig.UnmappedFolderFormat = "Attack on Titan";

            Mocker.GetMock<ISeriesRepository>()
                  .Setup(r => r.FindByFranchiseId(5))
                  .Returns(new List<Series> { new Series { Id = 1, AniDbId = 9541, FranchiseId = 5, Title = "Other" }, series });

            Subject.BuildFilePath(new List<Episode> { GivenEpisode(2, 1) }, series, GivenFile(), ".mkv")
                   .Should().StartWith(Path.Combine(@"C:\Test\Attack on Titan".AsOsAgnostic(), "Attack on Titan [anidb-10944]", "Season 01"));

            // A distinct name needs no suffix
            _namingConfig.UnmappedFolderFormat = "{Entry Title}";

            Subject.BuildFilePath(new List<Episode> { GivenEpisode(2, 1) }, series, GivenFile(), ".mkv")
                   .Should().StartWith(Path.Combine(@"C:\Test\Attack on Titan".AsOsAgnostic(), series.Title.TrimEnd('.'), "Season 01"));
        }

        [Test]
        public void should_not_use_the_unmapped_folder_in_entry_layout()
        {
            var series = GivenAttackOnTitanSequel();
            _namingConfig.FolderGrouping = FolderGrouping.Entry;

            var path = Subject.BuildFilePath(new List<Episode> { GivenEpisode(null, null) }, series, GivenFile(), ".mkv");

            path.Should().StartWith(Path.Combine(@"C:\Test\Attack on Titan".AsOsAgnostic(), "Season 01", "Attack on Titan - S01E01 - Episode Title"));
        }

        [Test]
        public void should_put_a_movie_in_its_own_movie_folder()
        {
            var series = GivenAttackOnTitanSequel();
            var movieRoot = @"C:\Test\Movies".AsOsAgnostic();

            series.Format = AnimeFormat.Movie;
            series.Title = "Kimetsu no Yaiba Movie";
            series.Path = Path.Combine(movieRoot, "Kimetsu no Yaiba Movie (2020)");
            _namingConfig.MovieRootFolder = movieRoot;
            _namingConfig.MovieLayout = MovieLayout.SeparateMovieFolder;

            Subject.BuildFilePath(new List<Episode> { GivenEpisode(null, null) }, series, GivenFile(), ".mkv")
                   .Should().Be(Path.Combine(series.Path, "Kimetsu no Yaiba Movie (2013).mkv"));

            series.RootFolderPath = @"C:\Test\TV".AsOsAgnostic();
            Subject.GetSeriesPath(series).Should().Be(Path.Combine(movieRoot, "Kimetsu no Yaiba Movie (2013)"));
        }

        [Test]
        public void should_put_an_unmapped_movie_in_the_franchise_folder_root()
        {
            var series = GivenAttackOnTitanSequel();

            series.Format = AnimeFormat.Movie;

            Subject.BuildFilePath(new List<Episode> { GivenEpisode(null, null) }, series, GivenFile(), ".mkv")
                   .Should().StartWith(series.Path + Path.DirectorySeparatorChar + "Attack on Titan - S01E01");
        }

        [Test]
        public void should_use_the_franchise_folder_as_series_path()
        {
            var series = GivenAttackOnTitanSequel();
            var root = @"C:\Test".AsOsAgnostic();
            series.RootFolderPath = root;

            Subject.GetSeriesPath(series).Should().Be(Path.Combine(root, "Attack on Titan"));

            Mocker.GetMock<IFranchiseRepository>()
                  .Setup(f => f.Find(5))
                  .Returns(new Franchise { Id = 5, Title = "Attack on Titan", Path = Path.Combine(root, "Renamed Folder") });

            Subject.GetSeriesPath(series).Should().Be(Path.Combine(root, "Renamed Folder"));
            Subject.GetFranchisePath(series).Should().Be(Path.Combine(root, "Attack on Titan"));
        }
    }
}
