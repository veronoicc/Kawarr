using System;
using System.Linq;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.MetadataSource.AniDb;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.Test.MetadataSource.AniDb
{
    [TestFixture]
    public class AniDbAnimeParserFixture : CoreTest
    {
        private AniDbAnime _snk;

        [SetUp]
        public void Setup()
        {
            _snk = AniDbAnimeParser.Parse(ReadAllText("Files/AniDb/9541.xml"));
        }

        [Test]
        public void should_parse_basic_fields()
        {
            _snk.Id.Should().Be(9541);
            _snk.Restricted.Should().BeFalse();
            _snk.Type.Should().Be("TV Series");
            _snk.EpisodeCount.Should().Be(25);
            _snk.StartDate.Should().Be(new DateTime(2013, 4, 7, 0, 0, 0, DateTimeKind.Utc));
            _snk.EndDate.Should().Be(new DateTime(2013, 9, 28, 0, 0, 0, DateTimeKind.Utc));
            _snk.Picture.Should().Be("221067.jpg");
            _snk.Rating.Should().Be(8.27m);
        }

        [Test]
        public void should_parse_snk_titles()
        {
            _snk.Titles.Should().Contain(t => t.Type == AnimeTitleType.Main && t.Language == "x-jat" && t.Title == "Shingeki no Kyojin");
            _snk.Titles.Should().Contain(t => t.Type == AnimeTitleType.Official && t.Language == "en" && t.Title == "Attack on Titan");
            _snk.Titles.Should().Contain(t => t.Type == AnimeTitleType.Official && t.Language == "ko" && t.Title == "진격의 거인");
            _snk.Titles.Should().Contain(t => t.Type == AnimeTitleType.Synonym && t.Language == "en");
            _snk.Titles.Should().Contain(t => t.Type == AnimeTitleType.Short && t.Title == "SnK");
        }

        [Test]
        public void should_parse_relations()
        {
            _snk.Relations.Should().HaveCount(5);
            _snk.Relations.Should().Contain(r => r.AniDbId == 10944 && r.RawType == "Sequel");
            _snk.Relations.Should().Contain(r => r.AniDbId == 11468 && r.RawType == "Alternative Setting");
            _snk.Relations.Should().Contain(r => r.AniDbId == 9826 && r.RawType == "Side Story");
            _snk.Relations.Single(r => r.AniDbId == 10944).Title.Should().Be("Shingeki no Kyojin Season 2");
        }

        [Test]
        public void should_parse_same_setting_and_other_relations()
        {
            var onePiece = AniDbAnimeParser.Parse(ReadAllText("Files/AniDb/69.xml"));

            onePiece.Relations.Should().Contain(r => r.AniDbId == 18131 && r.RawType == "Same Setting");
            onePiece.Relations.Should().Contain(r => r.AniDbId == 19265 && r.RawType == "Other");
        }

        [Test]
        public void should_parse_episode_types()
        {
            var regular = _snk.Episodes.Where(e => e.Type == 1).ToList();

            regular.Should().HaveCount(25);
            regular.Select(e => e.EpNo).Should().BeEquivalentTo(Enumerable.Range(1, 25).Select(i => i.ToString()));

            var s1 = _snk.Episodes.Single(e => e.EpNo == "S1");
            s1.Type.Should().Be(2);
            s1.Id.Should().Be(151521);
            s1.Length.Should().Be(25);
            s1.AirDate.Should().Be(new DateTime(2013, 7, 7, 0, 0, 0, DateTimeKind.Utc));
            s1.Titles["en"].Should().ContainEquivalentOf("Since That Day");
            s1.Titles["x-jat"].Should().Contain("Ano Hi kara");

            _snk.Episodes.Single(e => e.EpNo == "T1").Type.Should().Be(4);
            _snk.Episodes.Single(e => e.EpNo == "C2").Type.Should().Be(3);
        }

        [Test]
        public void should_parse_episode_summary_and_rating()
        {
            var episode4 = _snk.Episodes.Single(e => e.EpNo == "4");

            episode4.Summary.Should().StartWith("Annie proves her skill in a sparring session");
            episode4.Rating.Should().Be(7.53m);
        }

        [Test]
        public void should_parse_mal_resource()
        {
            _snk.Resources[2].Should().Contain("16498");
            _snk.Resources[2].First().Should().Be("16498");
        }

        [Test]
        public void should_parse_creators_and_tags()
        {
            _snk.Creators.Should().Contain(c => c.Id == 34645 && c.Type == "Animation Work" && c.Name == "Wit Studio");
            _snk.Tags.Should().Contain(t => t.Id == 2841 && t.Name == "action" && t.Weight == 500);
        }

        [Test]
        public void should_parse_description()
        {
            _snk.Description.Should().Contain("Eren");
        }

        [TestCase("<startdate>2010</startdate>", 2010, 1, 1)]
        [TestCase("<startdate>2010-04</startdate>", 2010, 4, 1)]
        [TestCase("<startdate>2010-04-17</startdate>", 2010, 4, 17)]
        [TestCase("<startdate>2010-00-00</startdate>", 2010, 1, 1)]
        public void should_parse_partial_dates(string element, int year, int month, int day)
        {
            var xml = $"<anime id=\"1\" restricted=\"false\"><type>OVA</type><episodecount>1</episodecount>{element}</anime>";

            AniDbAnimeParser.Parse(xml).StartDate.Should().Be(new DateTime(year, month, day, 0, 0, 0, DateTimeKind.Utc));
        }

        [TestCase("<startdate>0000</startdate>")]
        [TestCase("<startdate>0000-00-00</startdate>")]
        public void should_return_null_for_year_zero(string element)
        {
            var xml = $"<anime id=\"1\" restricted=\"false\"><type>OVA</type>{element}</anime>";

            AniDbAnimeParser.Parse(xml).StartDate.Should().BeNull();
        }

        [Test]
        public void should_leave_missing_dates_null()
        {
            var parsed = AniDbAnimeParser.Parse("<anime id=\"1\" restricted=\"true\"><type>OVA</type></anime>");

            parsed.StartDate.Should().BeNull();
            parsed.EndDate.Should().BeNull();
            parsed.Restricted.Should().BeTrue();
            parsed.Episodes.Should().BeEmpty();
        }

        [Test]
        public void should_throw_on_error_body()
        {
            Action act = () => AniDbAnimeParser.Parse("<error>Anime not found</error>");

            act.Should().Throw<AniDbException>();
        }

        [TestCase(69)]
        [TestCase(9541)]
        [TestCase(10944)]
        [TestCase(11803)]
        [TestCase(15441)]
        [TestCase(17617)]
        [TestCase(15113)]
        public void should_parse_every_recorded_fixture(int aid)
        {
            var parsed = AniDbAnimeParser.Parse(ReadAllText($"Files/AniDb/{aid}.xml"));

            parsed.Id.Should().Be(aid);
            parsed.Titles.Should().Contain(t => t.Type == AnimeTitleType.Main);
            parsed.Episodes.Should().NotBeEmpty();
        }
    }
}
