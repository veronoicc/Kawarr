using System.Collections.Generic;
using System.Linq;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Indexers.Fanzub;
using NzbDrone.Core.IndexerSearch.Definitions;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.IndexerTests.FanzubTests
{
    public class FanzubRequestGeneratorFixture : CoreTest<FanzubRequestGenerator>
    {
        private AnimeEpisodeSearchCriteria _animeSearchCriteria;
        private AnimeSeasonSearchCriteria _animeSeasonSearchCriteria;

        [SetUp]
        public void SetUp()
        {
            Subject.Settings = new FanzubSettings()
            {
                BaseUrl = "http://127.0.0.1:1234/",
            };

            _animeSearchCriteria = new AnimeEpisodeSearchCriteria()
            {
                SceneTitles = new List<string>() { "Naruto Shippuuden" },
                AbsoluteEpisodeNumber = 9,
                SeasonNumber = 1,
                EpisodeNumber = 9
            };

            _animeSeasonSearchCriteria = new AnimeSeasonSearchCriteria()
            {
                SceneTitles = new List<string>() { "Naruto Shippuuden" },
                SeasonNumber = 3,
            };
        }

        [Test]
        public void should_use_only_absolute_numbering_for_anime_search()
        {
            var results = Subject.GetSearchRequests(_animeSearchCriteria);

            results.GetAllTiers().Should().HaveCount(1);

            var page = results.GetAllTiers().First().First();

            page.Url.FullUri.Should().Contain("q=\"Naruto+Shippuuden%2009\"|\"Naruto+Shippuuden%20-%2009\"");
        }

        [Test]
        public void should_also_use_standard_numbering_for_anime_search()
        {
            Subject.Settings.AnimeStandardFormatSearch = true;
            var results = Subject.GetSearchRequests(_animeSearchCriteria);

            results.GetAllTiers().Should().HaveCount(1);

            var page = results.GetAllTiers().First().First();

            page.Url.FullUri.Should().Contain("q=\"Naruto+Shippuuden%2009\"|\"Naruto+Shippuuden%20-%2009\"|\"Naruto+Shippuuden%20S01E09\"|\"Naruto+Shippuuden%20-%20S01E09\"");
        }

        [Test]
        public void should_search_batch_by_title()
        {
            var results = Subject.GetSearchRequests(_animeSeasonSearchCriteria);

            results.GetAllTiers().Should().HaveCount(1);

            var page = results.GetAllTiers().First().First();

            page.Url.FullUri.Should().Contain("q=\"Naruto+Shippuuden\"|\"Naruto+Shippuuden%20batch\"");
        }

        [Test]
        public void should_not_search_batch_for_season_zero()
        {
            _animeSeasonSearchCriteria.SeasonNumber = 0;

            Subject.GetSearchRequests(_animeSeasonSearchCriteria).GetAllTiers().Should().BeEmpty();
        }

        [Test]
        public void should_search_special_by_fractional_number()
        {
            _animeSearchCriteria.AbsoluteEpisodeNumber = 0;
            _animeSearchCriteria.FractionalNumber = 12.5m;

            var page = Subject.GetSearchRequests(_animeSearchCriteria).GetAllTiers().Single().First();

            page.Url.FullUri.Should().Contain("q=\"Naruto+Shippuuden%2012.5\"|\"Naruto+Shippuuden%20-%2012.5\"");
        }

        [Test]
        public void should_not_search_special_without_any_number()
        {
            _animeSearchCriteria.AbsoluteEpisodeNumber = 0;
            _animeSearchCriteria.SeasonNumber = 0;
            _animeSearchCriteria.EpisodeNumber = 1;
            Subject.Settings.AnimeStandardFormatSearch = true;

            Subject.GetSearchRequests(_animeSearchCriteria).GetAllTiers().Should().BeEmpty();
        }
    }
}
