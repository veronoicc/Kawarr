using System.Collections.Generic;
using System.IO;
using System.Linq;
using FizzWare.NBuilder;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Disk;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.MediaFiles.Commands;
using NzbDrone.Core.MediaFiles.EpisodeImport;
using NzbDrone.Core.MediaFiles.Events;
using NzbDrone.Core.Messaging.Events;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.RootFolders;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Core.Tv;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.MediaFiles.DiskScanServiceTests
{
    [TestFixture]
    public class SharedFolderScanFixture : CoreTest<DiskScanService>
    {
        private string _rootFolder;
        private string _sharedFolder;
        private Series _first;
        private Series _second;
        private string _firstFile;
        private string _secondFile;
        private string _newFile;
        private string _firstSubtitle;
        private string _secondSubtitle;
        private string _seriesNfo;

        [SetUp]
        public void Setup()
        {
            _rootFolder = @"C:\Test\TV".AsOsAgnostic();
            _sharedFolder = @"C:\Test\TV\Attack on Titan".AsOsAgnostic();

            _first = Builder<Series>.CreateNew().With(s => s.Id = 1).With(s => s.Title = "Attack on Titan").With(s => s.Path = _sharedFolder).Build();
            _second = Builder<Series>.CreateNew().With(s => s.Id = 2).With(s => s.Title = "Attack on Titan Season 2").With(s => s.Path = _sharedFolder).Build();
            _first.AddOptions = null;
            _second.AddOptions = null;

            _firstFile = Path.Combine(_sharedFolder, "Season 01", "Attack on Titan - S01E01.mkv");
            _secondFile = Path.Combine(_sharedFolder, "Season 02", "Attack on Titan - S02E01.mkv");
            _newFile = Path.Combine(_sharedFolder, "Season 02", "Attack on Titan - S02E02.mkv");
            _firstSubtitle = Path.Combine(_sharedFolder, "Season 01", "Attack on Titan - S01E01.en.srt");
            _secondSubtitle = Path.Combine(_sharedFolder, "Season 02", "Attack on Titan - S02E01.en.srt");
            _seriesNfo = Path.Combine(_sharedFolder, "tvshow.nfo");

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.FolderExists(It.IsAny<string>()))
                  .Returns(true);

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.GetFiles(_sharedFolder, true))
                  .Returns(new[] { _firstFile, _secondFile, _newFile, _firstSubtitle, _secondSubtitle, _seriesNfo });

            Mocker.GetMock<IRootFolderService>()
                  .Setup(s => s.GetBestRootFolderPath(It.IsAny<string>()))
                  .Returns(_rootFolder);

            Mocker.GetMock<ISeriesService>()
                  .Setup(s => s.FindAllByPath(_sharedFolder))
                  .Returns(new List<Series> { _first, _second });

            Mocker.GetMock<ISeriesService>()
                  .Setup(s => s.GetAllSeries())
                  .Returns(new List<Series> { _first, _second });

            Mocker.GetMock<IMediaFileService>()
                  .Setup(s => s.GetFilesBySeries(1))
                  .Returns(new List<EpisodeFile> { new EpisodeFile { Id = 10, SeriesId = 1, RelativePath = Path.Combine("Season 01", "Attack on Titan - S01E01.mkv") } });

            Mocker.GetMock<IMediaFileService>()
                  .Setup(s => s.GetFilesBySeries(2))
                  .Returns(new List<EpisodeFile> { new EpisodeFile { Id = 20, SeriesId = 2, RelativePath = Path.Combine("Season 02", "Attack on Titan - S02E01.mkv") } });

            // The new file is episode 2 of the second entry
            var info = new ParsedEpisodeInfo { SeriesTitle = "Attack on Titan Season 2" };

            Mocker.GetMock<IParsingService>()
                  .Setup(s => s.ParsePath(_newFile))
                  .Returns(info);

            Mocker.GetMock<IParsingService>()
                  .Setup(s => s.GetSeries("Attack on Titan Season 2"))
                  .Returns(_second);

            Mocker.GetMock<IParsingService>()
                  .Setup(s => s.ResolveEpisodes(info, _second, null, false))
                  .Returns(new FranchiseResolution { Entry = _second, Episodes = new List<Episode> { new Episode { Id = 200, SeriesId = 2 } } });
        }

        [Test]
        public void should_scan_shared_folder_once_for_all_entries()
        {
            Subject.Scan(_first);

            // Video and non-video listing of the one folder, not once per entry
            Mocker.GetMock<IDiskProvider>()
                  .Verify(v => v.GetFiles(_sharedFolder, true), Times.Exactly(2));

            Mocker.GetMock<IMediaFileTableCleanupService>()
                  .Verify(v => v.Clean(_first, It.IsAny<List<string>>()), Times.Once());

            Mocker.GetMock<IMediaFileTableCleanupService>()
                  .Verify(v => v.Clean(_second, It.IsAny<List<string>>()), Times.Once());
        }

        [Test]
        public void should_scan_shared_folder_once_when_rescanning_the_whole_library()
        {
            Subject.Execute(new RescanSeriesCommand());

            Mocker.GetMock<IDiskProvider>()
                  .Verify(v => v.GetFiles(_sharedFolder, true), Times.Exactly(2));
        }

        [Test]
        public void should_assign_existing_files_to_owner()
        {
            Subject.Scan(_first);

            // The two files that are already stored are not imported again, by either entry
            Mocker.GetMock<IMakeImportDecision>()
                  .Verify(v => v.GetImportDecisions(It.Is<List<string>>(l => l.Contains(_firstFile) || l.Contains(_secondFile)), It.IsAny<Series>(), false), Times.Never());
        }

        [Test]
        public void should_assign_new_files_by_resolver()
        {
            Subject.Scan(_first);

            Mocker.GetMock<IMakeImportDecision>()
                  .Verify(v => v.GetImportDecisions(It.Is<List<string>>(l => l.Count == 1 && l[0] == _newFile), _second, false), Times.Once());

            Mocker.GetMock<IMakeImportDecision>()
                  .Verify(v => v.GetImportDecisions(It.IsAny<List<string>>(), _first, false), Times.Never());
        }

        [Test]
        public void should_hand_a_file_no_entry_claims_to_the_scanned_entry()
        {
            Mocker.GetMock<IParsingService>()
                  .Setup(s => s.ParsePath(_newFile))
                  .Returns((ParsedEpisodeInfo)null);

            Subject.Scan(_first);

            Mocker.GetMock<IMakeImportDecision>()
                  .Verify(v => v.GetImportDecisions(It.Is<List<string>>(l => l.Count == 1 && l[0] == _newFile), _first, false), Times.Once());
        }

        [Test]
        public void should_offer_extra_files_only_to_the_entry_whose_video_they_are_named_after()
        {
            Subject.Scan(_second);

            Mocker.GetMock<IEventAggregator>()
                  .Verify(v => v.PublishEvent(It.Is<SeriesScannedEvent>(e => e.Series.Id == 1 && e.PossibleExtraFiles.SequenceEqual(new[] { _firstSubtitle, _seriesNfo }))), Times.Once());

            Mocker.GetMock<IEventAggregator>()
                  .Verify(v => v.PublishEvent(It.Is<SeriesScannedEvent>(e => e.Series.Id == 2 && e.PossibleExtraFiles.SequenceEqual(new[] { _secondSubtitle }))), Times.Once());
        }

        [Test]
        public void should_leave_a_freshly_added_sibling_to_its_own_scan()
        {
            _second.AddOptions = new AddSeriesOptions { Monitor = MonitorTypes.All };

            Subject.Scan(_first);

            Mocker.GetMock<IMediaFileTableCleanupService>()
                  .Verify(v => v.Clean(_second, It.IsAny<List<string>>()), Times.Never());

            Mocker.GetMock<IEventAggregator>()
                  .Verify(v => v.PublishEvent(It.Is<SeriesScannedEvent>(e => e.Series.Id == 2)), Times.Never());

            Mocker.GetMock<IMakeImportDecision>()
                  .Verify(v => v.GetImportDecisions(It.IsAny<List<string>>(), _second, false), Times.Never());

            Mocker.GetMock<IEventAggregator>()
                  .Verify(v => v.PublishEvent(It.Is<SeriesScannedEvent>(e => e.Series.Id == 1)), Times.Once());
        }

        [Test]
        public void should_skip_the_scan_of_an_entry_that_was_scanned_while_waiting_for_the_folder()
        {
            using var firstInScan = new System.Threading.ManualResetEventSlim(false);
            using var release = new System.Threading.ManualResetEventSlim(false);
            var listings = 0;

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.GetFiles(_sharedFolder, true))
                  .Returns(() =>
                  {
                      if (System.Threading.Interlocked.Increment(ref listings) == 1)
                      {
                          firstInScan.Set();
                          release.Wait(System.TimeSpan.FromSeconds(10));
                      }

                      return new[] { _firstFile, _secondFile, _newFile };
                  });

            var running = System.Threading.Tasks.Task.Run(() => Subject.Scan(_first));

            firstInScan.Wait(System.TimeSpan.FromSeconds(10));

            // The second scan must stay blocked on the folder lock while the first one is listing
            var second = System.Threading.Tasks.Task.Run(() => Subject.Scan(_second));

            second.Wait(System.TimeSpan.FromMilliseconds(300)).Should().BeFalse();

            release.Set();
            running.Wait();
            second.Wait();

            // Video and non-video listing of the first scan only
            Mocker.GetMock<IDiskProvider>()
                  .Verify(v => v.GetFiles(_sharedFolder, true), Times.Exactly(2));
        }
    }
}
