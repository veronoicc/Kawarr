using System.Collections.Generic;
using System.Linq;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Indexers.FileList;
using NzbDrone.Core.IndexerSearch.Definitions;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.Test.IndexerTests.FileListTests
{
    public class FileListRequestGeneratorFixture : CoreTest<FileListRequestGenerator>
    {
        private AnimeEpisodeSearchCriteria _criteria;

        [SetUp]
        public void SetUp()
        {
            Subject.Settings = new FileListSettings
            {
                BaseUrl = "http://127.0.0.1:1234",
                Username = "user",
                Passkey = "pass",
                AnimeCategories = new[] { 24 }
            };

            _criteria = new AnimeEpisodeSearchCriteria
            {
                Series = new Series { ImdbId = "tt1234567" },
                SceneTitles = new List<string> { "Attack on Titan" },
                SeasonNumber = 1,
                EpisodeNumber = 5,
                AbsoluteEpisodeNumber = 5,
                Episodes = new List<Episode> { new Episode { SeasonNumber = 1, EpisodeNumber = 5 } }
            };
        }

        private List<string> Urls(AnimeEpisodeSearchCriteria criteria)
        {
            return Subject.GetSearchRequests(criteria).GetAllTiers().Select(t => t.First().Url.FullUri).ToList();
        }

        [Test]
        public void should_search_absolute_and_standard_numbers_for_episodes()
        {
            var urls = Urls(_criteria);

            urls.Should().Contain(u => u.Contains("&season=0&episode=5"));
            urls.Should().Contain(u => u.Contains("&season=1&episode=5"));
        }

        [Test]
        public void should_skip_absolute_tiers_for_specials_without_absolute_number()
        {
            _criteria.SeasonNumber = 0;
            _criteria.EpisodeNumber = 1;
            _criteria.AbsoluteEpisodeNumber = 0;
            _criteria.Episodes = new List<Episode> { new Episode { SeasonNumber = 0, EpisodeNumber = 1 } };

            var urls = Urls(_criteria);

            urls.Should().NotBeEmpty();
            urls.Should().NotContain(u => u.Contains("&episode=0"));
            urls.Should().OnlyContain(u => u.Contains("&season=0&episode=1"));
        }
    }
}
