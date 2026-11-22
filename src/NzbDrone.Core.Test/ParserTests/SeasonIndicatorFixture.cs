using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.ParserTests
{
    [TestFixture]
    public class SeasonIndicatorFixture : CoreTest
    {
        [TestCase("Title 2nd Season", "Title", 2)]
        [TestCase("Title 3rd Season", "Title", 3)]
        [TestCase("Title 4th Season", "Title", 4)]
        [TestCase("Title Season 3", "Title", 3)]
        [TestCase("Title S2", "Title", 2)]
        [TestCase("Title Second Season", "Title", 2)]
        [TestCase("Title Sixth Season", "Title", 6)]
        [TestCase("Title II", "Title", 2)]
        [TestCase("Title IV", "Title", 4)]
        [TestCase("Title X", "Title", 10)]
        [TestCase("Zoku Title", "Title", 2)]
        [TestCase("Title Zoku", "Title", 2)]
        public void should_parse_season_ordinal(string title, string baseTitle, int ordinal)
        {
            var result = Parser.Parser.ParseSeasonIndicator(title);

            result.BaseTitle.Should().Be(baseTitle);
            result.Ordinal.Should().Be(ordinal);
            result.IsFinal.Should().BeFalse();
        }

        [TestCase("Title Kanketsu-hen")]
        [TestCase("Title Kan")]
        public void should_parse_final_season(string title)
        {
            var result = Parser.Parser.ParseSeasonIndicator(title);

            result.BaseTitle.Should().Be("Title");
            result.Ordinal.Should().BeNull();
            result.IsFinal.Should().BeTrue();
        }

        [TestCase("Title")]
        [TestCase("Title Two")]
        [TestCase("Spy x Family")]
        [TestCase("Title ii")]
        public void should_not_find_indicator_in_plain_title(string title)
        {
            var result = Parser.Parser.ParseSeasonIndicator(title);

            result.BaseTitle.Should().Be(title);
            result.Ordinal.Should().BeNull();
            result.IsFinal.Should().BeFalse();
        }
    }
}
