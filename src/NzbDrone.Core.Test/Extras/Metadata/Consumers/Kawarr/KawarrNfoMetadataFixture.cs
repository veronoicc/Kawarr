using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Core.Datastore;
using NzbDrone.Core.Extras.Metadata;
using NzbDrone.Core.Extras.Metadata.Consumers.Kawarr;
using NzbDrone.Core.Franchises;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.Organizer;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.Test.Extras.Metadata.Consumers.Kawarr
{
    [TestFixture]
    public class KawarrNfoMetadataFixture : CoreTest<KawarrNfoMetadata>
    {
        private const string Folder = "/anime/Oreimo";

        private Series _tv;
        private Series _sequel;
        private Franchise _franchise;
        private NamingConfig _config;

        [SetUp]
        public void Setup()
        {
            _tv = new Series { Id = 1, AniDbId = 7525, FranchiseId = 5, Title = "Oreimo", TitleNative = "俺の妹", TitleRomaji = "Ore no Imouto", Path = Folder, TmdbId = 56353, TvdbId = 1, ImdbId = "tt1", Overview = "plot", Format = AnimeFormat.TvSeries };
            _sequel = new Series { Id = 2, AniDbId = 9134, FranchiseId = 5, Title = "Oreimo 2", Path = Folder, Format = AnimeFormat.TvSeries };
            _franchise = new Franchise { Id = 5, Title = "Oreimo Franchise", RootAniDbId = 7525 };
            _config = NamingConfig.Default;

            Subject.Definition = new MetadataDefinition { Settings = new KawarrNfoSettings() };

            Mocker.GetMock<INamingConfigService>().Setup(n => n.GetConfig()).Returns(() => _config);
            Mocker.GetMock<IFranchiseRepository>().Setup(f => f.Find(5)).Returns(_franchise);
            Mocker.GetMock<ISeriesRepository>().Setup(s => s.FindByFranchiseId(5)).Returns(() => new List<Series> { _tv, _sequel });
            Mocker.GetMock<IEpisodeRepository>()
                  .Setup(e => e.GetEpisodesBySeriesIds(It.IsAny<List<int>>()))
                  .Returns(new List<Episode>
                  {
                      new Episode { Id = 1, SeriesId = 1, SeasonNumber = 1, EpisodeNumber = 1, TmdbSeasonNumber = 1, TmdbEpisodeNumber = 1 },
                      new Episode { Id = 2, SeriesId = 2, SeasonNumber = 1, EpisodeNumber = 1, TmdbSeasonNumber = 2, TmdbEpisodeNumber = 1 }
                  });
        }

        private static EpisodeFile FileOf(params Episode[] episodes)
        {
            return new EpisodeFile { RelativePath = "Season 01/Oreimo - S01E01.mkv", Episodes = new LazyLoaded<List<Episode>>(episodes.ToList()) };
        }

        private static XElement Root(string contents) => XDocument.Parse(contents.Substring(contents.IndexOf("<", System.StringComparison.Ordinal))).Root;

        [Test]
        public void should_write_anidb_default_uniqueid()
        {
            var result = Subject.SeriesMetadata(_tv, SeriesMetadataReason.Scan);

            result.RelativePath.Should().Be("tvshow.nfo");

            var ids = Root(result.Contents).Elements("uniqueid").ToList();

            ids.Single(i => (string)i.Attribute("type") == "anidb").Should().Match<XElement>(i => i.Value == "7525" && (string)i.Attribute("default") == "true");
            ids.Select(i => (string)i.Attribute("type")).Should().Contain(new[] { "tmdb", "tvdb", "imdb" });
        }

        [Test]
        public void should_write_output_numbering_season_episode()
        {
            var episode = new Episode { SeasonNumber = 1, EpisodeNumber = 3, AniDbEpisodeId = 99, TmdbSeasonNumber = 2, TmdbEpisodeNumber = 5, Title = "T" };

            var root = Root(Subject.EpisodeMetadata(_tv, FileOf(episode)).Contents);

            root.Element("season").Value.Should().Be("2");
            root.Element("episode").Value.Should().Be("5");
            root.Element("uniqueid").Value.Should().Be("99");
            root.Element("uniqueid").Attribute("type").Value.Should().Be("anidb");
        }

        [Test]
        public void should_write_airsbefore_for_specials()
        {
            var before = new Episode { SeasonNumber = 0, EpisodeNumber = 1, AiredBeforeSeasonNumber = 2, AiredBeforeEpisodeNumber = 1 };
            var after = new Episode { SeasonNumber = 0, EpisodeNumber = 2, AiredAfterSeasonNumber = 2 };

            var first = Root(Subject.EpisodeMetadata(_tv, FileOf(before)).Contents);
            var second = Root(Subject.EpisodeMetadata(_tv, FileOf(after)).Contents);

            first.Element("airsbefore_season").Value.Should().Be("2");
            first.Element("airsbefore_episode").Value.Should().Be("1");
            first.Element("airsafter_season").Should().BeNull();
            second.Element("airsafter_season").Value.Should().Be("2");
            second.Element("airsbefore_season").Should().BeNull();
        }

        [Test]
        public void should_write_movie_nfo_with_tmdb_imdb_anidb()
        {
            _config.MovieLayout = MovieLayout.SeparateMovieFolder;
            _config.MovieRootFolder = "/anime/Movies";

            var movie = new Series { Id = 3, AniDbId = 12345, FranchiseId = 5, Title = "Movie", TmdbId = 777, ImdbId = "tt777", Format = AnimeFormat.Movie, Path = "/anime/Movies/Movie" };

            var result = Subject.SeriesMetadata(movie, SeriesMetadataReason.Scan);
            var root = Root(result.Contents);

            result.RelativePath.Should().Be("movie.nfo");
            root.Name.LocalName.Should().Be("movie");
            root.Elements("uniqueid").ToDictionary(i => (string)i.Attribute("type"), i => i.Value).Should().BeEquivalentTo(new Dictionary<string, string> { ["tmdb"] = "777", ["imdb"] = "tt777", ["anidb"] = "12345" });
        }

        [Test]
        public void should_write_set_and_namedseason()
        {
            var root = Root(Subject.SeriesMetadata(_tv, SeriesMetadataReason.Scan).Contents);

            root.Element("set").Element("name").Value.Should().Be("Oreimo Franchise");
            root.Elements("namedseason").ToDictionary(n => (string)n.Attribute("number"), n => n.Value).Should().BeEquivalentTo(new Dictionary<string, string> { ["1"] = "Oreimo", ["2"] = "Oreimo 2" });
        }

        [Test]
        public void should_let_only_the_lowest_id_entry_write_the_shared_tvshow_nfo()
        {
            Subject.SeriesMetadata(_sequel, SeriesMetadataReason.Scan).Should().BeNull();
        }

        [Test]
        public void should_describe_the_entry_with_entry_grouping()
        {
            _config.FolderGrouping = FolderGrouping.Entry;
            _sequel.Path = "/anime/Oreimo 2";
            _sequel.FranchiseId = 0;

            var root = Root(Subject.SeriesMetadata(_sequel, SeriesMetadataReason.Scan).Contents);

            root.Element("title").Value.Should().Be("Oreimo 2");
            root.Elements("uniqueid").Single(i => (string)i.Attribute("default") == "true").Value.Should().Be("9134");
            root.Element("set").Should().BeNull();
        }
    }
}
