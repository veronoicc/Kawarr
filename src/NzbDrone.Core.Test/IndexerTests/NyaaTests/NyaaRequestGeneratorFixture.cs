using System.Collections.Generic;
using System.Linq;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Indexers.Nyaa;
using NzbDrone.Core.IndexerSearch.Definitions;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.IndexerTests.NyaaTests
{
    public class NyaaRequestGeneratorFixture : CoreTest<NyaaRequestGenerator>
    {
        private AnimeEpisodeSearchCriteria _animeSearchCriteria;
        private AnimeSeasonSearchCriteria _animeSeasonSearchCriteria;

        [SetUp]
        public void SetUp()
        {
            Subject.Settings = new NyaaSettings()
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
                SeasonNumber = 3
            };
        }

        [Test]
        public void should_use_only_absolute_numbering_for_anime_search()
        {
            var results = Subject.GetSearchRequests(_animeSearchCriteria);

            results.GetTier(0).Should().HaveCount(2);
            var pages = results.GetTier(0).Take(2).Select(t => t.First()).ToList();

            pages[0].Url.FullUri.Should().Contain("term=Naruto+Shippuuden+9");
            pages[1].Url.FullUri.Should().Contain("term=Naruto+Shippuuden+09");
        }

        [Test]
        public void should_also_use_standard_numbering_for_anime_search()
        {
            Subject.Settings.AnimeStandardFormatSearch = true;
            var results = Subject.GetSearchRequests(_animeSearchCriteria);

            results.GetTier(0).Should().HaveCount(3);
            var pages = results.GetTier(0).Take(3).Select(t => t.First()).ToList();

            pages[0].Url.FullUri.Should().Contain("term=Naruto+Shippuuden+9");
            pages[1].Url.FullUri.Should().Contain("term=Naruto+Shippuuden+09");
            pages[2].Url.FullUri.Should().Contain("term=Naruto+Shippuuden+s01e09");
        }

        [Test]
        public void should_build_episode_query()
        {
            var pages = Subject.GetSearchRequests(_animeSearchCriteria).GetAllTiers().Select(t => t.First().Url.FullUri).ToList();

            pages.Should().HaveCount(2);
            pages[0].Should().EndWith("term=Naruto+Shippuuden+9");
            pages[1].Should().EndWith("term=Naruto+Shippuuden+09");
        }

        [Test]
        public void should_search_fractional_number_for_special()
        {
            _animeSearchCriteria.FractionalNumber = 12.5m;
            _animeSearchCriteria.AbsoluteEpisodeNumber = 0;

            var results = Subject.GetSearchRequests(_animeSearchCriteria);

            var pages = results.GetTier(0).Select(t => t.First().Url.FullUri).ToList();

            pages.Should().ContainSingle().Which.Should().Contain("term=Naruto+Shippuuden+12.5");
        }

        [Test]
        public void should_build_batch_queries()
        {
            var results = Subject.GetSearchRequests(_animeSeasonSearchCriteria);

            var pages = results.GetAllTiers().Select(t => t.First().Url.FullUri).ToList();

            pages.Should().HaveCount(2);
            pages.Should().Contain(p => p.EndsWith("term=Naruto+Shippuuden"));
            pages.Should().Contain(p => p.EndsWith("term=Naruto+Shippuuden+batch"));
        }

        [Test]
        public void should_build_batch_queries_per_title()
        {
            _animeSeasonSearchCriteria.SceneTitles = new List<string> { "Naruto", "Naruto Shippuuden" };

            var pages = Subject.GetSearchRequests(_animeSeasonSearchCriteria).GetAllTiers().Select(t => t.First().Url.FullUri).ToList();

            pages.Should().HaveCount(4);
            pages.Should().Contain(p => p.EndsWith("term=Naruto"));
            pages.Should().Contain(p => p.EndsWith("term=Naruto+batch"));
            pages.Should().Contain(p => p.EndsWith("term=Naruto+Shippuuden"));
            pages.Should().Contain(p => p.EndsWith("term=Naruto+Shippuuden+batch"));
        }

        [Test]
        public void should_not_search_batch_for_season_zero()
        {
            _animeSeasonSearchCriteria.SeasonNumber = 0;

            Subject.GetSearchRequests(_animeSeasonSearchCriteria).GetAllTiers().Should().BeEmpty();
        }
    }
}
