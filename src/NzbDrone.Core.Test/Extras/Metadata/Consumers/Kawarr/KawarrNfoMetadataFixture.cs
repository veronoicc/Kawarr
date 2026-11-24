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
using NzbDrone.Core.MediaCover;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.Organizer;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.Test.Extras.Metadata.Consumers.Kawarr
{
    [TestFixture]
    public class KawarrNfoMetadataFixture : CoreTest<KawarrNfoMetadata>
    {
        private const string Folder = "/anime/Attack on Titan";

        private Series _tv;
        private Series _sequel;
        private Franchise _franchise;
        private NamingConfig _config;

        [SetUp]
        public void Setup()
        {
            _tv = new Series { Id = 1, AniDbId = 9541, FranchiseId = 5, Title = "Attack on Titan", TitleNative = "進撃の巨人", TitleRomaji = "Shingeki no Kyojin", Path = Folder, TmdbId = 1429, TvdbId = 1, ImdbId = "tt1", Overview = "plot", Format = AnimeFormat.TvSeries };
            _sequel = new Series { Id = 2, AniDbId = 10944, FranchiseId = 5, Title = "Attack on Titan Season 2", Path = Folder, Format = AnimeFormat.TvSeries };
            _franchise = new Franchise { Id = 5, Title = "Attack on Titan Franchise", RootAniDbId = 9541 };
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
            return new EpisodeFile { RelativePath = "Season 01/Attack on Titan - S01E01.mkv", Episodes = new LazyLoaded<List<Episode>>(episodes.ToList()) };
        }

        private static XElement Root(string contents) => XDocument.Parse(contents.Substring(contents.IndexOf("<", System.StringComparison.Ordinal))).Root;

        [Test]
        public void should_write_anidb_default_uniqueid()
        {
            var result = Subject.SeriesMetadata(_tv, SeriesMetadataReason.Scan);

            result.RelativePath.Should().Be("tvshow.nfo");

            var ids = Root(result.Contents).Elements("uniqueid").ToList();

            ids.Single(i => (string)i.Attribute("type") == "anidb").Should().Match<XElement>(i => i.Value == "9541" && (string)i.Attribute("default") == "true");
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

            root.Element("set").Element("name").Value.Should().Be("Attack on Titan Franchise");
            root.Elements("namedseason").ToDictionary(n => (string)n.Attribute("number"), n => n.Value).Should().BeEquivalentTo(new Dictionary<string, string> { ["1"] = "Attack on Titan", ["2"] = "Attack on Titan Season 2" });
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
            _sequel.Path = "/anime/Attack on Titan Season 2";

            var root = Root(Subject.SeriesMetadata(_sequel, SeriesMetadataReason.Scan).Contents);

            root.Element("title").Value.Should().Be("Attack on Titan Season 2");
            root.Elements("uniqueid").Single(i => (string)i.Attribute("default") == "true").Value.Should().Be("10944");
            root.Element("set").Element("name").Value.Should().Be("Attack on Titan Franchise");
        }

        [Test]
        public void should_write_set_in_movie_nfo_with_entry_grouping()
        {
            _config.FolderGrouping = FolderGrouping.Entry;
            _config.MovieLayout = MovieLayout.SeparateMovieFolder;
            _config.MovieRootFolder = "/anime/Movies";

            var movie = new Series { Id = 3, AniDbId = 12345, FranchiseId = 5, Title = "Movie", Format = AnimeFormat.Movie, Path = "/anime/Movies/Movie" };

            Root(Subject.SeriesMetadata(movie, SeriesMetadataReason.Scan).Contents).Element("set").Element("name").Value.Should().Be("Attack on Titan Franchise");
        }

        [Test]
        public void should_write_anilist_and_mal_ids_and_omit_zero_ids()
        {
            _tv.AniListIds = new HashSet<int> { 16498 };
            _tv.MalIds = new HashSet<int> { 1234 };
            _tv.TmdbId = 0;
            _tv.TvdbId = 0;
            _tv.ImdbId = null;

            var ids = Root(Subject.SeriesMetadata(_tv, SeriesMetadataReason.Scan).Contents).Elements("uniqueid").ToDictionary(i => (string)i.Attribute("type"), i => i.Value);

            ids.Should().BeEquivalentTo(new Dictionary<string, string> { ["anidb"] = "9541", ["anilist"] = "16498", ["mal"] = "1234" });
        }

        [Test]
        public void should_escape_markup_and_omit_empty_plot_and_studio()
        {
            _tv.Title = "Tom & <Jerry>";
            _franchise.Title = "Tom & <Jerry>";
            _tv.Overview = null;
            _tv.Studios = new List<string>();

            var result = Subject.SeriesMetadata(_tv, SeriesMetadataReason.Scan);
            var root = Root(result.Contents);

            result.Contents.Should().Contain("Tom &amp; &lt;Jerry&gt;");
            root.Element("title").Value.Should().Be("Tom & <Jerry>");
            root.Element("plot").Should().BeNull();
            root.Element("studio").Should().BeNull();
        }

        [Test]
        public void should_take_images_from_the_same_entry_as_the_tvshow_urls()
        {
            // The franchise root is the sequel while the lowest-id entry (the file owner) is the first one
            _franchise.RootAniDbId = 10944;
            _tv.Images = new List<MediaCover.MediaCover> { new MediaCover.MediaCover(MediaCoverTypes.Poster, "http://tv/poster.jpg") };
            _sequel.Images = new List<MediaCover.MediaCover> { new MediaCover.MediaCover(MediaCoverTypes.Poster, "http://sequel/poster.jpg") };
            Mocker.GetMock<IMapCoversToLocal>().Setup(m => m.GetCoverPath(2, MediaCoverTypes.Poster, null)).Returns("/covers/2/poster.jpg");
            Mocker.GetMock<IMapCoversToLocal>().Setup(m => m.GetCoverPath(1, MediaCoverTypes.Poster, null)).Returns("/covers/1/poster.jpg");

            Root(Subject.SeriesMetadata(_tv, SeriesMetadataReason.Scan).Contents).Element("thumb").Value.Should().Be("http://sequel/poster.jpg");
            Subject.SeriesImages(_tv).Single().Url.Should().Be("/covers/2/poster.jpg");
        }
    }
}
