using System.Collections.Generic;
using System.Linq;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Indexers;
using NzbDrone.Core.Indexers.BroadcastheNet;
using NzbDrone.Core.IndexerSearch.Definitions;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.Test.IndexerTests.BroadcastheNetTests
{
    public class BroadcastheNetRequestGeneratorFixture : CoreTest<BroadcastheNetRequestGenerator>
    {
        private Series _series;

        [SetUp]
        public void SetUp()
        {
            Subject.Settings = new BroadcastheNetSettings
            {
                BaseUrl = "https://api.broadcasthe.net/",
                ApiKey = "abc"
            };

            Subject.PageSize = 100;

            _series = new Series { TvdbId = 433335 };
        }

        private AnimeEpisodeSearchCriteria AnimeEpisode(int seasonNumber, params int[] episodeNumbers)
        {
            return new AnimeEpisodeSearchCriteria
            {
                Series = _series,
                SceneTitles = new List<string> { "Series Title" },
                SeasonNumber = seasonNumber,
                EpisodeNumber = episodeNumbers.First(),
                Episodes = episodeNumbers
                    .Select(e => new Episode { SeasonNumber = seasonNumber, EpisodeNumber = e })
                    .ToList()
            };
        }

        private static List<string> QueriedNames(IndexerPageableRequestChain chain, int tier)
        {
            return chain.GetTier(tier)
                .Select(pageable => pageable.First().HttpRequest.ContentSummary)
                .ToList();
        }

        [Test]
        public void should_not_search_without_a_tvdb_id()
        {
            _series.TvdbId = 0;

            Subject.GetSearchRequests(AnimeEpisode(1, 99)).GetAllTiers().Should().BeEmpty();
        }

        [Test]
        public void should_not_add_season_zero_wildcard_for_specials()
        {
            var names = QueriedNames(Subject.GetSearchRequests(AnimeEpisode(0, 1)), 0);

            names.Should().ContainSingle().Which.Should().Contain(@"""Name"":""S00E%01""");
            names.Should().NotContain(n => n.Contains("Season 0%"));
        }

        [Test]
        public void should_add_season_wildcard_for_regular_episodes()
        {
            var names = QueriedNames(Subject.GetSearchRequests(AnimeEpisode(1, 5)), 0);

            names.Should().HaveCount(2);
            names[1].Should().Contain(@"""Name"":""Season 1%""");
        }

        [TestCase(99, "S01E%99")]
        [TestCase(100, "S01E100")]
        public void should_search_for_three_digit_episode_number_for_anime(int episodeNumber, string expected)
        {
            var criteria = new AnimeEpisodeSearchCriteria
            {
                Series = _series,
                SceneTitles = new List<string> { "Series Title" },
                SeasonNumber = 1,
                EpisodeNumber = episodeNumber,
                AbsoluteEpisodeNumber = episodeNumber,
                Episodes = new List<Episode> { new Episode { SeasonNumber = 1, EpisodeNumber = episodeNumber } }
            };

            var results = Subject.GetSearchRequests(criteria);

            results.Tiers.Should().Be(1);
            QueriedNames(results, 0)[0].Should().Contain($@"""Name"":""{expected}""");
        }
    }
}
