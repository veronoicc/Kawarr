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
    [TestFixture]
    public class LibraryAwareParsingFixture : CoreTest<ParsingService>
    {
        private const string OreimoTitle = "Ore no Imouto ga Konna ni Kawaii Wake ga Nai";

        private List<Series> _library;
        private Series _oshiNoKo;
        private Series _oreimo;
        private Episode _episode11;

        [SetUp]
        public void Setup()
        {
            _oshiNoKo = new Series { Id = 1, AniDbId = 1, FranchiseId = 1, TvdbId = 100, Title = "Oshi no Ko", Titles = [new AnimeTitle { Title = "【推しの子】", Language = "ja" }] };
            _oreimo = new Series { Id = 2, AniDbId = 7525, FranchiseId = 2, TvdbId = 200, Title = OreimoTitle, Titles = [new AnimeTitle { Title = "Oreimo", Language = "en" }] };
            _library = [_oshiNoKo, _oreimo];

            _episode11 = new Episode { Id = 11, SeriesId = 1, SeasonNumber = 1, EpisodeNumber = 11 };

            Mocker.GetMock<ISeriesService>().Setup(s => s.GetAllSeries()).Returns(() => _library);
            Mocker.GetMock<ISeriesService>()
                  .Setup(s => s.FindAllByTitle(It.IsAny<string>()))
                  .Returns((string title) => _library.Where(s => s.Title.CleanSeriesTitle() == title.CleanSeriesTitle()).ToList());
            Mocker.GetMock<ISeriesService>()
                  .Setup(s => s.FindSeries(It.IsAny<IEnumerable<int>>()))
                  .Returns((IEnumerable<int> ids) => _library.Where(s => ids.Contains(s.Id)).ToList());
            Mocker.GetMock<ISeriesService>().Setup(s => s.FindByTvdbId(It.IsAny<int>())).Returns((int id) => _library.FirstOrDefault(s => s.TvdbId == id));
            Mocker.GetMock<IFranchiseRepository>().Setup(f => f.All()).Returns(new List<Franchise>());
            Mocker.GetMock<IEpisodeService>().Setup(e => e.FindEpisode(1, 1, 11)).Returns(_episode11);
            Mocker.GetMock<IEpisodeService>().Setup(e => e.GetEpisodesBySeason(2, 1)).Returns([new Episode { Id = 21, SeriesId = 2, SeasonNumber = 1, EpisodeNumber = 1 }]);

            Mocker.SetConstant<IAnimeTitleIndex>(Mocker.Resolve<AnimeTitleIndex>());
            Mocker.SetConstant<ILibraryAwareParser>(Mocker.Resolve<LibraryAwareParser>());
            Mocker.SetConstant<IFranchiseEpisodeResolver>(Mocker.Resolve<FranchiseEpisodeResolver>());
        }

        [Test]
        public void should_reach_map_with_library_series_for_bracketed_native_title()
        {
            var info = Subject.ParseTitle("[Group] 【推しの子】 - 11 [1080p]");

            info.SeriesTitle.Should().Be("Oshi no Ko");

            var remote = Subject.Map(info, 0, imdbId: null);

            remote.Series.Should().Be(_oshiNoKo);
            remote.Episodes.Should().ContainSingle().Which.Should().Be(_episode11);
        }

        [Test]
        public void should_map_animated_commentary_extra_of_oreimo_without_episodes()
        {
            var info = Subject.ParseTitle("[scub22] Oreimo Animated Commentary (BD 1080p x264 Hi10P FLAC) | " + OreimoTitle + " Animated Commentary");

            info.IsSeasonExtra.Should().BeTrue();

            var remote = Subject.Map(info, 0, imdbId: null);

            remote.Series.Should().Be(_oreimo);
            remote.ParsedEpisodeInfo.AbsoluteEpisodeNumbers.Should().BeEmpty();
            info.FullSeason.Should().BeFalse();
            remote.Episodes.Should().BeNullOrEmpty();
        }

        [Test]
        public void should_not_map_unresolved_season_indicator_onto_first_entry()
        {
            var info = Subject.ParseTitle("[Group] Oreimo S02 [BD 1080p]");

            // The numeric id lookup is what would otherwise attach the pack to the only entry in the library
            var remote = Subject.Map(info, _oreimo.TvdbId, imdbId: null);

            remote.Episodes.Should().BeNullOrEmpty();
            Mocker.GetMock<IEpisodeService>().Verify(e => e.GetEpisodesBySeason(2, 1), Times.Never());
        }

        [Test]
        public void should_return_no_series_and_no_episodes_for_numeric_title_not_in_library()
        {
            _library.Clear();

            var info = Subject.ParseTitle("[SubsPlease] 86 - 05 (1080p) [ABCD1234].mkv");
            var remote = Subject.Map(info, 0, imdbId: null);

            remote.Series.Should().BeNull();
            remote.Episodes.Should().BeNullOrEmpty();
        }

        [Test]
        public void should_parse_path_by_file_name_against_library_first()
        {
            var info = Subject.ParsePath("/downloads/Whatever/[Group] 【推しの子】 - 11 [1080p].mkv");

            info.SeriesTitle.Should().Be("Oshi no Ko");
            info.AbsoluteEpisodeNumbers.Should().Equal(11);
        }

        [TestCase("05.mkv")]
        [TestCase("[Group] MP100 - 05 [BD].mkv")]
        public void should_give_each_file_of_a_batch_folder_only_its_own_number(string file)
        {
            _library.Add(new Series { Id = 3, AniDbId = 3, FranchiseId = 3, Title = "Mob Psycho 100", Titles = [new AnimeTitle { Title = "Mob Psycho 100", Language = "x-jat" }] });

            var info = Subject.ParsePath("/downloads/[Group] Mob Psycho 100 (01-12) [BD]/" + file);

            info.Should().NotBeNull();
            info.AbsoluteEpisodeNumbers.Should().Equal(5);
        }

        [Test]
        public void should_keep_regex_numbers_and_use_folder_series_when_regex_title_is_unknown()
        {
            _library.Add(new Series { Id = 3, AniDbId = 3, FranchiseId = 3, Title = "Mob Psycho 100", Titles = [new AnimeTitle { Title = "Mob Psycho 100", Language = "x-jat" }] });

            var info = Subject.ParsePath("/downloads/[Group] Mob Psycho 100 [BD 1080p]/[Group] MP100 - 05 [BD].mkv");

            info.Should().NotBeNull();
            info.SeriesTitle.Should().Be("Mob Psycho 100");
            info.AbsoluteEpisodeNumbers.Should().Equal(5);
            info.FullSeason.Should().BeFalse();
        }
    }
}
