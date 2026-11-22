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
        private AniDbAnime _oreimo;

        [SetUp]
        public void Setup()
        {
            _oreimo = AniDbAnimeParser.Parse(ReadAllText("Files/AniDb/7525.xml"));
        }

        [Test]
        public void should_parse_basic_fields()
        {
            _oreimo.Id.Should().Be(7525);
            _oreimo.Restricted.Should().BeFalse();
            _oreimo.Type.Should().Be("TV Series");
            _oreimo.EpisodeCount.Should().Be(12);
            _oreimo.StartDate.Should().Be(new DateTime(2010, 10, 3, 0, 0, 0, DateTimeKind.Utc));
            _oreimo.EndDate.Should().Be(new DateTime(2010, 12, 19, 0, 0, 0, DateTimeKind.Utc));
            _oreimo.Picture.Should().Be("221835.jpg");
            _oreimo.Rating.Should().Be(6.14m);
        }

        [Test]
        public void should_parse_oreimo_titles()
        {
            _oreimo.Titles.Should().Contain(t => t.Type == AnimeTitleType.Main && t.Language == "x-jat" && t.Title == "Ore no Imouto ga Konna ni Kawaii Wake ga Nai");
            _oreimo.Titles.Should().Contain(t => t.Type == AnimeTitleType.Official && t.Language == "en" && t.Title == "Oreimo");
            _oreimo.Titles.Should().Contain(t => t.Type == AnimeTitleType.Official && t.Language == "ja" && t.Title == "俺の妹がこんなに可愛いわけがない");
            _oreimo.Titles.Should().Contain(t => t.Type == AnimeTitleType.Synonym && t.Language == "en");
            _oreimo.Titles.Should().Contain(t => t.Type == AnimeTitleType.Short && t.Title == "oreimo");
        }

        [Test]
        public void should_parse_relations()
        {
            _oreimo.Relations.Should().HaveCount(3);
            _oreimo.Relations.Should().Contain(r => r.AniDbId == 9134 && r.RawType == "Sequel");
            _oreimo.Relations.Should().Contain(r => r.AniDbId == 11981 && r.RawType == "Same Setting");
            _oreimo.Relations.Should().Contain(r => r.AniDbId == 8693 && r.RawType == "Other");
            _oreimo.Relations.Single(r => r.AniDbId == 9134).Title.Should().Be("Ore no Imouto ga Konna ni Kawaii Wake ga Nai.");
        }

        [Test]
        public void should_parse_episode_types()
        {
            var regular = _oreimo.Episodes.Where(e => e.Type == 1).ToList();

            regular.Should().HaveCount(12);
            regular.Select(e => e.EpNo).Should().BeEquivalentTo(Enumerable.Range(1, 12).Select(i => i.ToString()));

            var s1 = _oreimo.Episodes.Single(e => e.EpNo == "S1");
            s1.Type.Should().Be(2);
            s1.Id.Should().Be(126577);
            s1.Length.Should().Be(30);
            s1.AirDate.Should().Be(new DateTime(2011, 2, 22, 0, 0, 0, DateTimeKind.Utc));
            s1.Titles["en"].Should().ContainEquivalentOf("True Route");
            s1.Titles["x-jat"].Should().Contain("True Route");

            _oreimo.Episodes.Single(e => e.EpNo == "T2").Type.Should().Be(4);
            _oreimo.Episodes.Single(e => e.EpNo == "C2").Type.Should().Be(3);
        }

        [Test]
        public void should_parse_episode_summary_and_rating()
        {
            var episode4 = _oreimo.Episodes.Single(e => e.EpNo == "4");

            episode4.Summary.Should().StartWith("While Kirino has her school friends over");
            episode4.Rating.Should().Be(6.56m);
        }

        [Test]
        public void should_parse_mal_resource()
        {
            _oreimo.Resources[2].Should().Contain("8769");
            _oreimo.Resources[2].First().Should().Be("8769");
        }

        [Test]
        public void should_parse_creators_and_tags()
        {
            _oreimo.Creators.Should().Contain(c => c.Id == 28474 && c.Type == "Animation Work" && c.Name == "AIC Build");
            _oreimo.Tags.Should().Contain(t => t.Id == 2853 && t.Name == "comedy" && t.Weight == 400);
        }

        [Test]
        public void should_parse_description()
        {
            _oreimo.Description.Should().Contain("Kousaka Kyousuke");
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

        [TestCase(9134)]
        [TestCase(7656)]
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
