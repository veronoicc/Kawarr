using System.Linq;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.ParserTests
{
    [TestFixture]
    public class AnimeBatchParserFixture : CoreTest
    {
        [TestCase("[Group] Title - 01-12 [1080p]", 1, 12)]
        [TestCase("[Group] Title - 01~12 [1080p]", 1, 12)]
        [TestCase("[Group] Title (01-26) [1080p]", 1, 26)]
        [TestCase("[Group] Title - 01-12 + OVA [BD 1080p]", 1, 12)]
        public void should_parse_absolute_range(string title, int first, int last)
        {
            var result = Parser.Parser.ParseTitle(title);

            result.Should().NotBeNull();
            result.SeriesTitle.Should().Be("Title");
            result.AbsoluteEpisodeNumbers.Should().Equal(Enumerable.Range(first, last - first + 1));
        }

        [TestCase("[Group] Title [Batch] [1080p]")]
        [TestCase("[Group] Title (Batch) [1080p]")]
        [TestCase("[Group] Title Complete [BD 1080p]")]
        [TestCase("[Group] Title Complete Series [BD 1080p]")]
        public void should_parse_batch_without_numbers_as_full_entry(string title)
        {
            var result = Parser.Parser.ParseTitle(title);

            result.Should().NotBeNull();
            result.SeriesTitle.Should().Be("Title");
            result.FullSeason.Should().BeTrue();
            result.AbsoluteEpisodeNumbers.Should().BeEmpty();
        }

        [Test]
        public void should_parse_season_plus_ova_as_full_season()
        {
            var result = Parser.Parser.ParseTitle("[Group] Title S01 + OVA [BD 1080p]");

            result.Should().NotBeNull();
            result.SeriesTitle.Should().Be("Title");
            result.FullSeason.Should().BeTrue();
            result.SeasonNumbers.Should().Equal(1);
        }

        [Test]
        public void should_parse_multi_season_batch()
        {
            var result = Parser.Parser.ParseTitle("[Group] Title S1-S2 [BD]");

            result.Should().NotBeNull();
            result.SeriesTitle.Should().Be("Title");
            result.FullSeason.Should().BeTrue();
            result.IsMultiSeason.Should().BeTrue();
            result.SeasonNumbers.Should().Equal(1, 2);
        }
    }
}
