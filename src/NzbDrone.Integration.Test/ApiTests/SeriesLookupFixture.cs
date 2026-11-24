using FluentAssertions;
using NUnit.Framework;

namespace NzbDrone.Integration.Test.ApiTests
{
    [TestFixture]
    public class SeriesLookupFixture : IntegrationTest
    {
        [TestCase("death note", "Death Note")]
        [TestCase("steins gate", "Steins;Gate")]
        public void lookup_new_series_by_title(string term, string title)
        {
            var series = Series.Lookup(term);

            series.Should().NotBeEmpty();
            series.Should().Contain(c => c.Title == title);
        }

        [Test]
        public void lookup_new_series_by_anidbid()
        {
            var series = Series.Lookup("anidb:" + DeathNoteAniDbId);

            series.Should().NotBeEmpty();
            series.Should().Contain(c => c.Title == DeathNoteTitle);
        }

        [Test]
        [Ignore("Unreliable")]
        public void lookup_random_series_using_asterix()
        {
            var series = Series.Lookup("*");

            series.Should().NotBeEmpty();
        }
    }
}
