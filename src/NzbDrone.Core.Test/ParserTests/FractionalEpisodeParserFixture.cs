using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.ParserTests
{
    [TestFixture]
    public class FractionalEpisodeParserFixture : CoreTest
    {
        [TestCase("[Group] Title - 12.5 [1080p]", 12.5)]
        [TestCase("[Group] Title - 13.5 [1080p]", 13.5)]
        public void should_parse_fractional_episode_as_special(string title, double episode)
        {
            var result = Parser.Parser.ParseTitle(title);

            result.Should().NotBeNull();
            result.SeriesTitle.Should().Be("Title");
            result.SpecialAbsoluteEpisodeNumbers.Should().Equal((decimal)episode);
            result.AbsoluteEpisodeNumbers.Should().BeEmpty();
            result.Special.Should().BeTrue();
        }
    }
}
