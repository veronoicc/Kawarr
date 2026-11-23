using System.Collections.Generic;
using System.Linq;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Disk;
using NzbDrone.Core.Download;
using NzbDrone.Core.Download.TrackedDownloads;
using NzbDrone.Core.Franchises;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.MediaFiles.EpisodeImport;
using NzbDrone.Core.MediaFiles.EpisodeImport.Aggregation;
using NzbDrone.Core.MediaFiles.EpisodeImport.Aggregation.Aggregators;
using NzbDrone.Core.MetadataSource.AniDb;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.Test.ParserTests.ParsingServiceTests
{
    [TestFixture]
    public class FranchiseParsingFixture : CoreTest<ParsingService>
    {
        private readonly List<Series> _library = new();
        private readonly Dictionary<int, List<Episode>> _episodes = new();

        [SetUp]
        public void Setup()
        {
            _library.Clear();
            _episodes.Clear();

            GivenEntry(1, 12, "Title");
            GivenEntry(2, 13, "Title");

            Mocker.GetMock<ISeriesService>().Setup(s => s.FindAllByTitle(It.IsAny<string>()))
                  .Returns((string title) => _library.Where(s => s.Title.CleanSeriesTitle() == title.CleanSeriesTitle()).ToList());
            Mocker.GetMock<ISeriesService>().Setup(s => s.FindByFranchiseId(1)).Returns(() => _library.ToList());
            Mocker.GetMock<IEpisodeService>().Setup(e => e.GetEpisodeBySeries(It.IsAny<int>())).Returns((int id) => _episodes[id]);
            Mocker.GetMock<ISeriesService>().Setup(s => s.FindAllByTitle(It.IsAny<string>(), It.IsAny<int>())).Returns(new List<Series>());
            Mocker.GetMock<IEpisodeService>().Setup(e => e.FindEpisode(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>()))
                  .Returns((int id, int season, int number) => _episodes[id].FirstOrDefault(e => e.SeasonNumber == season && e.EpisodeNumber == number));
            Mocker.GetMock<IEpisodeService>().Setup(e => e.GetEpisodesBySeason(It.IsAny<int>(), It.IsAny<int>()))
                  .Returns((int id, int season) => _episodes[id].Where(e => e.SeasonNumber == season).ToList());
            Mocker.GetMock<IAnimeTitleIndex>().Setup(i => i.GetMainStoryChain(1))
                  .Returns(() => new List<MainStoryEntry> { new(1, 1, 12, 0), new(2, _library.Any(s => s.Id == 2) ? 2 : null, 13, 12) });
            Mocker.GetMock<IAniDbTitlesService>().Setup(t => t.GetTitles(2))
                  .Returns(new List<AniDbTitle> { new() { AniDbId = 2, Title = "Title Second", Type = "main" } });

            Mocker.SetConstant<IFranchiseEpisodeResolver>(Mocker.Resolve<FranchiseEpisodeResolver>());
        }

        private void GivenEntry(int id, int count, string title)
        {
            _library.Add(new Series { Id = id, AniDbId = id, FranchiseId = 1, Title = title, CleanTitle = title.CleanSeriesTitle() });
            _episodes[id] = Enumerable.Range(1, count)
                                      .Select(n => new Episode { Id = (id * 1000) + n, SeriesId = id, SeasonNumber = 1, EpisodeNumber = n })
                                      .ToList();
        }

        private static ParsedEpisodeInfo Absolute(string title, int number) => new()
        {
            SeriesTitle = title,
            SeriesTitleInfo = new SeriesTitleInfo { Title = title },
            SeasonNumbers = [0],
            AbsoluteEpisodeNumbers = [number]
        };

        [Test]
        public void should_resolve_rss_grab_derived_flows_in_title_mode_like_the_grab_did()
        {
            var info = Absolute("Title", 13);

            var grabbed = Subject.Map(info, 0, imdbId: null);
            var tracked = Subject.Map(info, _library[1], grabbed.ResolutionMode);
            var completed = Subject.ResolveGrabbedEpisodes(info, _library[1], grabbed.ResolutionMode);

            grabbed.ResolutionMode.Should().Be(GrabResolutionMode.Title);
            grabbed.Series.Id.Should().Be(2);
            grabbed.Episodes.Select(e => e.Id).Should().Equal(2001);
            tracked.Episodes.Select(e => e.Id).Should().Equal(2001);
            completed.Episodes.Select(e => e.Id).Should().Equal(2001);
        }

        [Test]
        public void should_resolve_entry_search_grab_in_explicit_mode_for_pending_tracked_and_completed_flows()
        {
            _library[1].CleanTitle = "title";

            var criteria = new IndexerSearch.Definitions.AnimeEpisodeSearchCriteria { Series = _library[1], Episodes = new List<Episode>() };
            var info = Absolute("Title", 5);
            var grabbed = Subject.Map(info, 0, null, criteria);

            grabbed.ResolutionMode.Should().Be(GrabResolutionMode.Explicit);
            grabbed.Episodes.Select(e => e.Id).Should().Equal(2005);
            Subject.Map(info, _library[1], GrabResolutionMode.Explicit).Episodes.Select(e => e.Id).Should().Equal(2005);
            Subject.ResolveGrabbedEpisodes(info, _library[1], GrabResolutionMode.Explicit).Episodes.Select(e => e.Id).Should().Equal(2005);
        }

        [Test]
        public void should_not_import_losing_entry_files_onto_winner_for_title_mode_continuation_batch()
        {
            var batch = Absolute("Title", 1);

            batch.AbsoluteEpisodeNumbers = Enumerable.Range(1, 25).ToArray();

            var grabbed = Subject.Map(batch, 0, imdbId: null);

            grabbed.ResolutionMode.Should().Be(GrabResolutionMode.Title);
            grabbed.Series.Id.Should().Be(2);
            grabbed.Episodes.Select(e => e.Id).Should().Equal(Enumerable.Range(1, 13).Select(n => 2000 + n));

            Subject.ResolveGrabbedEpisodes(Absolute("Title", 5), _library[1], GrabResolutionMode.Title).Episodes.Should().BeEmpty();
            Subject.ResolveGrabbedEpisodes(Absolute("Title", 17), _library[1], GrabResolutionMode.Title).Episodes.Select(e => e.Id).Should().Equal(2005);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void should_keep_the_chosen_entry_for_manual_overrides(bool identicalTitles)
        {
            if (!identicalTitles)
            {
                _library[1].Title = "Title Second";
                _library[1].CleanTitle = "titlesecond";
            }

            var info = Absolute("Title", 5);

            Subject.Map(info, _library[1], GrabResolutionMode.Manual).Episodes.Select(e => e.Id).Should().Equal(2005);
            Subject.ResolveGrabbedEpisodes(info, _library[1], GrabResolutionMode.Manual).Episodes.Select(e => e.Id).Should().Equal(2005);

            if (!identicalTitles)
            {
                // The title names only S1: without the manual mode the grabbed entry's numbers are lost
                Subject.ResolveGrabbedEpisodes(info, _library[1], GrabResolutionMode.Explicit).Episodes.Should().BeEmpty();
            }
        }

        [Test]
        public void should_use_title_mode_when_the_entry_search_did_not_short_circuit_to_the_searched_entry()
        {
            _library[1].CleanTitle = "other";

            var criteria = new IndexerSearch.Definitions.AnimeEpisodeSearchCriteria { Series = _library[1], Episodes = new List<Episode>() };
            var info = Absolute("Title", 13);
            var grabbed = Subject.Map(info, 0, null, criteria);

            grabbed.ResolutionMode.Should().Be(GrabResolutionMode.Title);
            grabbed.Series.Id.Should().Be(2);
            grabbed.Episodes.Select(e => e.Id).Should().Equal(2001);
            Subject.ResolveGrabbedEpisodes(info, _library[1], grabbed.ResolutionMode).Episodes.Select(e => e.Id).Should().Equal(2001);
        }

        [Test]
        public void should_resolve_explicit_entry_own_numbers_even_with_identical_titles()
        {
            for (var n = 1; n <= 13; n++)
            {
                Subject.GetEpisodes(Absolute("Title", n), _library[1]).Select(e => e.Id).Should().Equal(2000 + n);
            }
        }

        [Test]
        public void should_map_entry_search_numbers_onto_the_searched_entry()
        {
            _library[1].CleanTitle = "title";

            var criteria = new IndexerSearch.Definitions.AnimeEpisodeSearchCriteria { Series = _library[1], Episodes = new List<Episode>() };

            var remote = Subject.Map(Absolute("Title", 5), 0, null, criteria);

            remote.Series.Id.Should().Be(2);
            remote.Episodes.Select(e => e.Id).Should().Equal(2005);
        }

        [Test]
        public void should_keep_own_number_when_title_names_the_second_entry()
        {
            _library[1].Title = "Title Second";

            Subject.GetEpisodes(Absolute("Title Second", 13), _library[1]).Select(e => e.Id).Should().Equal(2013);
        }

        [Test]
        public void should_report_missing_sibling_without_mapping_onto_the_first_entry()
        {
            _library.RemoveAll(s => s.Id == 2);

            var remote = Subject.Map(Absolute("Title", 14), 0, imdbId: null);

            remote.Episodes.Should().BeEmpty();
            remote.MissingSiblingAniDbId.Should().Be(2);
            remote.MissingSiblingTitle.Should().Be("Title Second");
        }

        [Test]
        public void should_report_missing_sibling_for_season_episode()
        {
            _library.RemoveAll(s => s.Id == 2);

            var info = new ParsedEpisodeInfo
            {
                SeriesTitle = "Title",
                SeriesTitleInfo = new SeriesTitleInfo { Title = "Title" },
                SeasonNumbers = [2],
                EpisodeNumbers = [2]
            };

            var remote = Subject.Map(info, 0, imdbId: null);

            remote.Episodes.Should().BeEmpty();
            remote.MissingSiblingAniDbId.Should().Be(2);
        }

        [Test]
        public void should_keep_title_ambiguous_when_an_off_chain_entry_shares_the_alias()
        {
            GivenEntry(3, 2, "Title");

            var result = Subject.GetSeriesMatch("Title - 05");

            result.Series.Should().BeNull();
            result.AmbiguousSeries.Select(s => s.Id).Should().BeEquivalentTo(new[] { 1, 2, 3 });
        }

        private Mock<IParsingService> _parsing;

        private List<ImportDecision> ImportBatch(int grabbedEntry, GrabResolutionMode? mode, IEnumerable<string> batchFiles = null, bool untracked = false, bool diskScan = false)
        {
            var series = _library.First(s => s.Id == grabbedEntry);
            var files = (batchFiles ?? Enumerable.Range(1, 24).Select(n => $"/downloads/batch/Title - {n:00}.mkv")).ToList();

            foreach (var entry in _library)
            {
                entry.Path = "/library/Title";
            }

            var parsing = _parsing = new Mock<IParsingService>();
            parsing.Setup(p => p.ParsePath(It.IsAny<string>()))
                   .Returns((string path) => Absolute("Title", FileNumber(path)));
            parsing.Setup(p => p.ResolveEpisodes(It.IsAny<ParsedEpisodeInfo>(), It.IsAny<Series>(), null, true))
                   .Returns((ParsedEpisodeInfo i, Series s, IndexerSearch.Definitions.SearchCriteriaBase c, bool r) => Subject.ResolveEpisodes(i, s, c, r));
            parsing.Setup(p => p.ResolveGrabbedEpisodes(It.IsAny<ParsedEpisodeInfo>(), It.IsAny<Series>(), It.IsAny<GrabResolutionMode>()))
                   .Returns((ParsedEpisodeInfo i, Series s, GrabResolutionMode m) => Subject.ResolveGrabbedEpisodes(i, s, m));
            parsing.Setup(p => p.ResolveBatchFileEpisodes(It.IsAny<ParsedEpisodeInfo>(), It.IsAny<Series>()))
                   .Returns((ParsedEpisodeInfo i, Series s) => Subject.ResolveBatchFileEpisodes(i, s));

            var aggregator = new AggregateEpisodes(parsing.Object);
            var aggregation = new Mock<IAggregationService>();
            aggregation.Setup(a => a.Augment(It.IsAny<LocalEpisode>(), It.IsAny<DownloadClientItem>()))
                       .Returns((LocalEpisode e, DownloadClientItem d) => aggregator.Aggregate(e, d));

            var mediaFiles = new Mock<IMediaFileService>();
            mediaFiles.Setup(m => m.FilterExistingFiles(It.IsAny<List<string>>(), It.IsAny<Series>())).Returns((List<string> f, Series s) => f);

            var tracked = new Mock<ITrackedDownloadService>();

            if (mode.HasValue)
            {
                tracked.Setup(t => t.Find("abc")).Returns(new TrackedDownload { RemoteEpisode = new RemoteEpisode { Series = series, ResolutionMode = mode.Value } });
            }

            var decisionMaker = new ImportDecisionMaker(
                new List<IImportDecisionEngineSpecification>(),
                mediaFiles.Object,
                aggregation.Object,
                new Mock<IDiskProvider>().Object,
                new Mock<IDetectSample>().Object,
                tracked.Object,
                new Mock<ILocalEpisodeCustomFormatCalculationService>().Object,
                parsing.Object,
                NLog.LogManager.GetCurrentClassLogger());

            if (diskScan)
            {
                return decisionMaker.GetImportDecisions(files, series, false);
            }

            return untracked
                ? decisionMaker.GetImportDecisions(files, series, null, null, null, true)
                : decisionMaker.GetImportDecisions(files, series, new DownloadClientItem { DownloadId = "abc" }, null, null, false, false);
        }

        [TestCase(1)]
        [TestCase(2)]
        public void should_import_every_file_of_a_cross_entry_batch_into_its_own_entry_and_episode(int searchedEntry)
        {
            var decisions = ImportBatch(searchedEntry, GrabResolutionMode.Explicit);

            decisions.Should().HaveCount(24).And.OnlyContain(d => d.Approved);
            decisions.Select(d => d.LocalEpisode.Episodes.Single().Id).Should().OnlyHaveUniqueItems();

            foreach (var decision in decisions)
            {
                var n = int.Parse(System.IO.Path.GetFileNameWithoutExtension(decision.LocalEpisode.Path).Split(' ').Last());
                var (entry, number) = n <= 12 ? (1, n) : (2, n - 12);

                decision.LocalEpisode.Series.Id.Should().Be(entry, $"file {n}");
                decision.LocalEpisode.Episodes.Single().Id.Should().Be((entry * 1000) + number, $"file {n}");
            }
        }

        [Test]
        public void should_reject_files_of_a_sibling_entry_that_is_not_in_the_library()
        {
            _library.RemoveAll(s => s.Id == 2);

            var decisions = ImportBatch(1, GrabResolutionMode.Explicit);

            decisions.Take(12).Should().OnlyContain(d => d.Approved && d.LocalEpisode.Series.Id == 1);
            decisions.Skip(12).Should().OnlyContain(d => !d.Approved);
            decisions.Skip(12).Should().OnlyContain(d => d.Rejections.Single().Message == "Entry not in library: Title Second (add it?)");
        }

        [Test]
        public void should_reject_base_title_files_of_a_sibling_grab_instead_of_importing_them_into_the_first_entry()
        {
            // The grab was entry 2, the files are named "Title - 01..12": no file belongs to entry 2, so nothing may be redirected into entry 1
            var files = Enumerable.Range(1, 12).Select(n => $"/downloads/batch/Title - {n:00}.mkv");

            var decisions = ImportBatch(2, GrabResolutionMode.Title, files);

            decisions.Should().HaveCount(12).And.OnlyContain(d => !d.Approved);
            decisions.Should().OnlyContain(d => d.LocalEpisode.Series.Id == 2);
        }

        [Test]
        public void should_not_redirect_when_files_only_repeat_the_same_episode()
        {
            var files = new[] { "/downloads/batch/Title - 05.mkv", "/downloads/batch/Title - 05v2.mkv", "/downloads/batch/Title - 06.mkv" };

            var decisions = ImportBatch(1, GrabResolutionMode.Explicit, files);

            decisions.Should().OnlyContain(d => d.Approved && d.LocalEpisode.Series.Id == 1 && !d.LocalEpisode.ResolvedToSiblingEntry);
            _parsing.Verify(p => p.ResolveBatchFileEpisodes(It.IsAny<ParsedEpisodeInfo>(), It.IsAny<Series>()), Times.Never());
        }

        [Test]
        public void should_split_an_untracked_download_folder_batch_across_entries()
        {
            var decisions = ImportBatch(1, null, untracked: true);

            decisions.Should().HaveCount(24).And.OnlyContain(d => d.Approved);

            foreach (var decision in decisions)
            {
                var n = FileNumber(decision.LocalEpisode.Path);

                decision.LocalEpisode.Series.Id.Should().Be(n <= 12 ? 1 : 2, $"file {n}");
            }
        }

        [Test]
        public void should_not_redirect_disk_scan_files()
        {
            var decisions = ImportBatch(1, null, untracked: true, diskScan: true);

            decisions.Take(12).Should().OnlyContain(d => d.Approved && d.LocalEpisode.Series.Id == 1);
            decisions.Skip(12).Should().OnlyContain(d => !d.Approved);
            _parsing.Verify(p => p.ResolveBatchFileEpisodes(It.IsAny<ParsedEpisodeInfo>(), It.IsAny<Series>()), Times.Never());
        }

        private static int FileNumber(string path) => int.Parse(System.Text.RegularExpressions.Regex.Match(System.IO.Path.GetFileName(path), @"- (\d+)").Groups[1].Value);
    }
}
