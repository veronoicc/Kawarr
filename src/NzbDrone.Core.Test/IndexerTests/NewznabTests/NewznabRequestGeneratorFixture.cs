using System.Collections.Generic;
using System.Linq;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Core.Indexers;
using NzbDrone.Core.Indexers.Newznab;
using NzbDrone.Core.IndexerSearch.Definitions;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.IndexerTests.NewznabTests
{
    public class NewznabRequestGeneratorFixture : CoreTest<NewznabRequestGenerator>
    {
        private AnimeEpisodeSearchCriteria _animeSearchCriteria;
        private AnimeSeasonSearchCriteria _animeSeasonSearchCriteria;
        private NewznabCapabilities _capabilities;

        [SetUp]
        public void SetUp()
        {
            Subject.Definition = new IndexerDefinition
            {
                Name = "Newznab"
            };

            Subject.Settings = new NewznabSettings()
            {
                BaseUrl = "http://127.0.0.1:1234/",
                Categories = new[] { 1, 2 },
                AnimeCategories = new[] { 3, 4 },
                ApiKey = "abcd",
            };

            _animeSearchCriteria = new AnimeEpisodeSearchCriteria()
            {
                Series = new Tv.Series { TvdbId = 20, ImdbId = "t40", TmdbId = 50 },
                SceneTitles = new List<string>() { "Monkey+Island" },
                AbsoluteEpisodeNumber = 100,
                SeasonNumber = 5,
                EpisodeNumber = 4
            };

            _animeSeasonSearchCriteria = new AnimeSeasonSearchCriteria()
            {
                Series = new Tv.Series { TvdbId = 20, ImdbId = "t40", TmdbId = 50 },
                SceneTitles = new List<string> { "Monkey Island" },
                SeasonNumber = 3,
            };

            _capabilities = new NewznabCapabilities { SupportedTvSearchParameters = new[] { "q", "tvdbid", "season", "ep" } };

            Mocker.GetMock<INewznabCapabilitiesProvider>()
                .Setup(v => v.GetCapabilities(It.IsAny<NewznabSettings>()))
                .Returns(_capabilities);
        }

        [Test]
        public void should_not_assume_tvdbid_support_by_default()
        {
            new NewznabCapabilities().SupportedTvSearchParameters.Should().Equal("q", "season", "ep");
        }

        [Test]
        public void should_use_all_categories_for_feed()
        {
            var results = Subject.GetRecentRequests();

            results.GetAllTiers().Should().HaveCount(1);

            var page = results.GetAllTiers().First().First();

            page.Url.Query.Should().Contain("&cat=1,2,3,4&");
        }

        [Test]
        public void should_not_have_duplicate_categories()
        {
            Subject.Settings.Categories = new[] { 1, 2, 3 };

            var results = Subject.GetRecentRequests();

            results.GetAllTiers().Should().HaveCount(1);

            var page = results.GetAllTiers().First().First();

            page.Url.FullUri.Should().Contain("&cat=1,2,3,4&");
        }

        [Test]
        public void should_use_only_anime_categories_for_anime_search()
        {
            var results = Subject.GetSearchRequests(_animeSearchCriteria);

            results.GetAllTiers().Should().HaveCount(2);

            var pages = results.GetTier(0).Select(t => t.First()).ToList();

            pages[0].Url.FullUri.Should().Contain("&cat=3,4&");
            pages[1].Url.FullUri.Should().Contain("&cat=3,4&");
        }

        [Test]
        public void should_use_mode_search_for_anime()
        {
            var results = Subject.GetSearchRequests(_animeSearchCriteria);

            results.GetAllTiers().Should().HaveCount(2);

            results.GetAllTiers().First().First().Url.FullUri.Should().Contain("?t=tvsearch&");
            results.GetAllTiers().Last().First().Url.FullUri.Should().Contain("?t=search&");
        }

        [Test]
        public void should_return_subsequent_pages()
        {
            var results = Subject.GetSearchRequests(_animeSearchCriteria);

            results.GetAllTiers().Should().HaveCount(2);

            var pages = results.GetAllTiers().First().Take(3).ToList();

            pages[0].Url.FullUri.Should().Contain("&offset=0&");
            pages[1].Url.FullUri.Should().Contain("&offset=100&");
            pages[2].Url.FullUri.Should().Contain("&offset=200&");
        }

        [Test]
        public void should_not_get_unlimited_pages()
        {
            var results = Subject.GetSearchRequests(_animeSearchCriteria);

            results.GetAllTiers().Should().HaveCount(2);

            var pages = results.GetAllTiers().First().Take(500).ToList();

            pages.Count.Should().BeLessThan(500);
        }

        [Test]
        public void should_use_only_absolute_numbering_for_anime_search()
        {
            var results = Subject.GetSearchRequests(_animeSearchCriteria);

            results.GetAllTiers().Should().HaveCount(2);

            var pages = results.GetTier(0).Select(t => t.First()).ToList();

            pages[0].Url.FullUri.Should().Contain("tvdbid=20&q=100");
            pages[1].Url.FullUri.Should().Contain("q=Monkey%20Island+100");
        }

        [Test]
        public void should_also_use_standard_numbering_for_anime_search()
        {
            Subject.Settings.AnimeStandardFormatSearch = true;
            var results = Subject.GetSearchRequests(_animeSearchCriteria);

            results.GetTier(0).Should().HaveCount(4);
            var pages = results.GetTier(0).Select(t => t.First()).ToList();

            pages[0].Url.FullUri.Should().Contain("tvdbid=20&q=100");
            pages[1].Url.FullUri.Should().Contain("tvdbid=20&season=5&ep=4");
            pages[2].Url.FullUri.Should().Contain("q=Monkey%20Island+100");
            pages[3].Url.FullUri.Should().Contain("q=Monkey%20Island&season=5&ep=4");
        }

        [Test]
        public void should_build_batch_text_queries_per_title()
        {
            var urls = Subject.GetSearchRequests(_animeSeasonSearchCriteria).GetAllTiers().Select(t => t.First().Url.FullUri).ToList();

            urls.Should().HaveCount(2);
            urls.Should().OnlyContain(u => u.Contains("?t=search&") && !u.Contains("season="));
            urls.Should().Contain(u => u.Contains("q=Monkey%20Island") && !u.Contains("+batch"));
            urls.Should().Contain(u => u.Contains("q=Monkey%20Island+batch"));
        }

        [Test]
        public void should_build_batch_text_queries_for_both_titles()
        {
            _animeSeasonSearchCriteria.SceneTitles = new List<string> { "Monkey Island", "Monkey Island Revenge" };

            var urls = Subject.GetSearchRequests(_animeSeasonSearchCriteria).GetAllTiers().Select(t => t.First().Url.FullUri).ToList();

            urls.Should().HaveCount(4);
            urls.Should().Contain(u => u.Contains("q=Monkey%20Island%20Revenge") && !u.Contains("+batch"));
            urls.Should().Contain(u => u.Contains("q=Monkey%20Island%20Revenge+batch"));
        }

        [Test]
        public void should_search_by_eid_when_supported()
        {
            _capabilities.SupportedSearchParameters = new[] { "q", "aid", "eid" };
            _capabilities.SupportsAniDbEpisodeSearch = true;
            _animeSearchCriteria.AniDbEpisodeId = 126577;

            var results = Subject.GetSearchRequests(_animeSearchCriteria);

            results.GetAllTiers().Should().HaveCount(1);

            var url = results.GetAllTiers().First().First().Url.FullUri;

            url.Should().Contain("?t=search&");
            url.Should().Contain("&eid=126577");
            url.Should().NotContain("q=");
            url.Should().NotContain("tvdbid");
        }

        [Test]
        public void should_add_aid_tier_after_eid_tier()
        {
            _capabilities.SupportedSearchParameters = new[] { "q", "aid", "eid" };
            _capabilities.SupportsAniDbEpisodeSearch = true;
            _capabilities.SupportsAniDbAnimeSearch = true;
            _animeSearchCriteria.AniDbEpisodeId = 126577;
            _animeSearchCriteria.AniDbId = 9541;

            var chain = Subject.GetSearchRequests(_animeSearchCriteria);

            chain.Tiers.Should().Be(2);
            chain.GetTier(0).First().First().Url.FullUri.Should().Contain("&eid=126577");
            chain.GetTier(1).First().First().Url.FullUri.Should().Contain("&aid=9541").And.NotContain("eid=");
        }

        [Test]
        public void should_search_only_aid_when_eid_not_supported()
        {
            _capabilities.SupportedSearchParameters = new[] { "q", "aid" };
            _capabilities.SupportsAniDbAnimeSearch = true;
            _animeSearchCriteria.AniDbEpisodeId = 126577;
            _animeSearchCriteria.AniDbId = 9541;

            var tiers = Subject.GetSearchRequests(_animeSearchCriteria).GetAllTiers().ToList();

            tiers.Should().HaveCount(1);
            tiers[0].First().Url.FullUri.Should().Contain("&aid=9541").And.NotContain("eid=");
        }

        [Test]
        public void should_search_only_eid_when_aid_not_supported()
        {
            _capabilities.SupportedSearchParameters = new[] { "q", "eid" };
            _capabilities.SupportsAniDbEpisodeSearch = true;
            _animeSearchCriteria.AniDbEpisodeId = 126577;
            _animeSearchCriteria.AniDbId = 9541;

            var tiers = Subject.GetSearchRequests(_animeSearchCriteria).GetAllTiers().ToList();

            tiers.Should().HaveCount(1);
            tiers[0].First().Url.FullUri.Should().Contain("&eid=126577");
        }

        [Test]
        public void should_search_by_aid_for_entry_search()
        {
            _capabilities.SupportedSearchParameters = new[] { "q", "aid", "eid" };
            _capabilities.SupportsAniDbAnimeSearch = true;
            _animeSeasonSearchCriteria.AniDbId = 9541;
            _animeSeasonSearchCriteria.SeasonNumber = 1;

            var results = Subject.GetSearchRequests(_animeSeasonSearchCriteria);

            results.GetAllTiers().Should().HaveCount(1);

            var url = results.GetAllTiers().First().First().Url.FullUri;

            url.Should().Contain("?t=search&");
            url.Should().Contain("&aid=9541");
            url.Should().NotContain("q=");
        }

        [Test]
        public void should_fall_back_to_text_without_caps()
        {
            _animeSearchCriteria.AniDbEpisodeId = 126577;

            var results = Subject.GetSearchRequests(_animeSearchCriteria);

            results.GetAllTiers().SelectMany(t => t).Should().OnlyContain(r => !r.Url.FullUri.Contains("eid="));
            results.GetAllTiers().SelectMany(t => t).Should().Contain(r => r.Url.FullUri.Contains("q="));
        }

        [Test]
        public void should_fall_back_to_text_when_episode_id_is_missing()
        {
            _capabilities.SupportedSearchParameters = new[] { "q", "aid", "eid" };
            _capabilities.SupportsAniDbEpisodeSearch = true;
            _animeSearchCriteria.AniDbEpisodeId = 0;

            var results = Subject.GetSearchRequests(_animeSearchCriteria);

            results.GetAllTiers().SelectMany(t => t).Should().OnlyContain(r => !r.Url.FullUri.Contains("eid="));
            results.GetAllTiers().SelectMany(t => t).Should().Contain(r => r.Url.FullUri.Contains("q=Monkey%20Island+100"));
        }

        [Test]
        public void should_not_search_aid_for_season_zero()
        {
            _capabilities.SupportedSearchParameters = new[] { "q", "aid", "eid" };
            _capabilities.SupportsAniDbAnimeSearch = true;
            _animeSeasonSearchCriteria.AniDbId = 9541;
            _animeSeasonSearchCriteria.SeasonNumber = 0;

            Subject.GetSearchRequests(_animeSeasonSearchCriteria).GetAllTiers().Should().BeEmpty();
        }

        [Test]
        public void should_search_special_by_fractional_number()
        {
            _animeSearchCriteria.AbsoluteEpisodeNumber = 0;
            _animeSearchCriteria.FractionalNumber = 12.5m;

            var urls = Subject.GetSearchRequests(_animeSearchCriteria).GetAllTiers().Select(t => t.First().Url.FullUri).ToList();

            urls.Should().Contain(u => u.Contains("tvdbid=20&q=12.5"));
            urls.Should().Contain(u => u.Contains("q=Monkey%20Island+12.5"));
        }

        [Test]
        public void should_not_send_zero_number_queries_for_special_without_numbers()
        {
            _animeSearchCriteria.AbsoluteEpisodeNumber = 0;

            Subject.GetSearchRequests(_animeSearchCriteria).GetAllTiers().Should().BeEmpty();
        }
    }
}
