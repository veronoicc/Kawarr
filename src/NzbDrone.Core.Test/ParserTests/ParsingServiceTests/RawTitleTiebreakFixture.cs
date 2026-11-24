using System.Collections.Generic;
using System.Linq;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Core.Franchises;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.Test.ParserTests.ParsingServiceTests
{
    // AniDB tells these two entries (S1 9541, S2 10944) apart only by the trailing period of the title (synthetic: the real S2 title differs)
    [TestFixture]
    public class RawTitleTiebreakFixture : CoreTest<ParsingService>
    {
        private const string S1Title = "Shingeki no Kyojin";
        private const string S2Title = "Shingeki no Kyojin.";

        private readonly List<Series> _library = new();
        private readonly Dictionary<int, List<Episode>> _episodes = new();

        [SetUp]
        public void Setup()
        {
            _library.Clear();
            _episodes.Clear();

            GivenEntry(9541, 25, S1Title);
            GivenEntry(10944, 12, S2Title);

            Mocker.GetMock<ISeriesService>().Setup(s => s.GetAllSeries()).Returns(() => _library);
            Mocker.GetMock<ISeriesService>().Setup(s => s.FindAllByTitle(It.IsAny<string>()))
                  .Returns((string title) => _library.Where(s => s.Title.CleanSeriesTitle() == title.CleanSeriesTitle()).ToList());
            Mocker.GetMock<ISeriesService>().Setup(s => s.FindAllByTitle(It.IsAny<string>(), It.IsAny<int>())).Returns(new List<Series>());
            Mocker.GetMock<ISeriesService>().Setup(s => s.FindSeries(It.IsAny<IEnumerable<int>>()))
                  .Returns((IEnumerable<int> ids) => _library.Where(s => ids.Contains(s.Id)).ToList());
            Mocker.GetMock<ISeriesService>().Setup(s => s.FindByFranchiseId(1)).Returns(() => _library.ToList());
            Mocker.GetMock<IFranchiseRepository>().Setup(f => f.All()).Returns(new List<Franchise>());
            Mocker.GetMock<IFranchiseService>().Setup(f => f.GetCachedMainStoryChain(1))
                  .Returns(new List<MainStoryEntry> { new(9541, 9541, 25, 0), new(10944, 10944, 12, 25) });

            Mocker.GetMock<IEpisodeService>().Setup(e => e.GetEpisodeBySeries(It.IsAny<int>())).Returns((int id) => _episodes[id]);
            Mocker.GetMock<IEpisodeService>().Setup(e => e.FindEpisode(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>()))
                  .Returns((int id, int season, int number) => _episodes[id].FirstOrDefault(e => e.SeasonNumber == season && e.EpisodeNumber == number));
            Mocker.GetMock<IEpisodeService>().Setup(e => e.GetEpisodesBySeason(It.IsAny<int>(), It.IsAny<int>()))
                  .Returns((int id, int season) => _episodes[id].Where(e => e.SeasonNumber == season).ToList());

            Mocker.SetConstant<IAnimeTitleIndex>(Mocker.Resolve<AnimeTitleIndex>());
            Mocker.SetConstant<ILibraryAwareParser>(Mocker.Resolve<LibraryAwareParser>());
            Mocker.SetConstant<IFranchiseEpisodeResolver>(Mocker.Resolve<FranchiseEpisodeResolver>());
        }

        private void GivenEntry(int id, int count, string title)
        {
            _library.Add(new Series { Id = id, AniDbId = id, FranchiseId = 1, Title = title, CleanTitle = title.CleanSeriesTitle() });
            _episodes[id] = Enumerable.Range(1, count)
                                      .Select(n => new Episode { Id = (id * 1000) + n, SeriesId = id, SeasonNumber = 1, EpisodeNumber = n, AbsoluteEpisodeNumber = (id == 10944 ? 25 : 0) + n })
                                      .ToList();
        }

        [TestCase("[SubsPlease] " + S2Title + " - 02 (1080p) [ABCD1234].mkv", 10944, 10944002, false)]
        [TestCase("[SubsPlease] " + S1Title + " - 02 (1080p) [ABCD1234].mkv", 9541, 9541002, false)]
        [TestCase("[SubsPlease] " + S1Title + " - 27 (1080p) [ABCD1234].mkv", 10944, 10944002, false)]
        [TestCase("[SubsPlease] " + S2Title + " - 02 (1080p) [ABCD1234].mkv", 10944, 10944002, true)]
        [TestCase("[SubsPlease] " + S1Title + " - 02 (1080p) [ABCD1234].mkv", 9541, 9541002, true)]
        [TestCase("[SubsPlease] " + S1Title + " - 27 (1080p) [ABCD1234].mkv", 10944, 10944002, true)]
        public void should_pick_entry_by_exact_raw_title_and_absolute_chain(string release, int seriesId, int episodeKey, bool englishDisplay)
        {
            if (englishDisplay)
            {
                GivenEnglishDisplayTitles();
            }

            var info = Subject.ParseTitle(release);
            var remote = Subject.Map(info, 0, imdbId: null);

            remote.Series.Should().NotBeNull();
            remote.Series.Id.Should().Be(seriesId);
            remote.Episodes.Should().ContainSingle().Which.Id.Should().Be(episodeKey);
        }

        // The entry search short-circuit must not claim a release that names the sibling entry exactly
        [TestCase(10944, S1Title, 9541)]
        [TestCase(9541, S2Title, 10944)]
        [TestCase(10944, S2Title, 10944)]
        [TestCase(9541, S1Title, 9541)]
        public void should_not_let_entry_search_claim_a_release_naming_the_sibling(int searchedId, string releaseTitle, int expectedId)
        {
            var criteria = new IndexerSearch.Definitions.AnimeEpisodeSearchCriteria { Series = _library.Single(s => s.Id == searchedId), Episodes = new List<Episode>() };
            var info = Subject.ParseTitle("[SubsPlease] " + releaseTitle + " - 02 (1080p) [ABCD1234].mkv");

            Subject.Map(info, 0, null, criteria).Series.Id.Should().Be(expectedId);
        }

        private void GivenEnglishDisplayTitles()
        {
            _library[0].Titles = [new AnimeTitle { Title = S1Title, Language = "x-jat" }, new AnimeTitle { Title = "Attack on Titan", Language = "en" }];
            _library[0].Title = "Attack on Titan";
            _library[0].CleanTitle = "attackontitan";
            _library[1].Titles = [new AnimeTitle { Title = S2Title, Language = "x-jat" }, new AnimeTitle { Title = "Attack on Titan 2", Language = "en" }];
            _library[1].Title = "Attack on Titan 2";
            _library[1].CleanTitle = "attackontitan2";
        }
    }
}
