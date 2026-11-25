using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FizzWare.NBuilder;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Disk;
using NzbDrone.Core.Franchises;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.Organizer;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Core.Tv;
using NzbDrone.Core.Tv.Commands;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.TvTests
{
    [TestFixture]
    public class MoveSeriesServiceFixture : CoreTest<MoveSeriesService>
    {
        private Series _series;
        private MoveSeriesCommand _command;
        private BulkMoveSeriesCommand _bulkCommand;

        [SetUp]
        public void Setup()
        {
            _series = Builder<Series>
                .CreateNew()
                .Build();

            _command = new MoveSeriesCommand
                       {
                           SeriesId = 1,
                           SourcePath = @"C:\Test\TV\Series".AsOsAgnostic(),
                           DestinationPath = @"C:\Test\TV2\Series".AsOsAgnostic()
                       };

            _bulkCommand = new BulkMoveSeriesCommand
                       {
                           Series = new List<BulkMoveSeries>
                                    {
                                        new BulkMoveSeries
                                        {
                                            SeriesId = 1,
                                            SourcePath = @"C:\Test\TV\Series".AsOsAgnostic()
                                        }
                                    },
                           DestinationRootFolder = @"C:\Test\TV2".AsOsAgnostic()
                       };

            Mocker.GetMock<ISeriesService>()
                  .Setup(s => s.GetSeries(It.IsAny<int>()))
                  .Returns(_series);

            Mocker.GetMock<ISeriesService>()
                  .Setup(s => s.FindAllByPath(It.IsAny<string>()))
                  .Returns(new List<Series>());

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.FolderExists(It.IsAny<string>()))
                  .Returns(true);
        }

        private void GivenFailedMove()
        {
            Mocker.GetMock<IDiskTransferService>()
                  .Setup(s => s.TransferFolder(It.IsAny<string>(), It.IsAny<string>(), TransferMode.Move))
                  .Throws<IOException>();
        }

        [Test]
        public void should_log_error_when_move_throws_an_exception()
        {
            GivenFailedMove();

            Subject.Execute(_command);

            ExceptionVerification.ExpectedErrors(1);
        }

        [Test]
        public void should_revert_series_path_on_error()
        {
            GivenFailedMove();

            Subject.Execute(_command);

            ExceptionVerification.ExpectedErrors(1);

            Mocker.GetMock<ISeriesService>()
                  .Verify(v => v.UpdateSeries(It.IsAny<Series>(), It.IsAny<bool>(), It.IsAny<bool>()), Times.Once());
        }

        [Test]
        public void should_update_series_path_after_successful_move()
        {
            Subject.Execute(_command);

            Mocker.GetMock<IDiskTransferService>()
                  .Verify(v => v.TransferFolder(_command.SourcePath, _command.DestinationPath, TransferMode.Move), Times.Once());

            Mocker.GetMock<ISeriesService>()
                  .Verify(v => v.UpdateSeries(It.Is<Series>(s => s.Path == _command.DestinationPath), It.IsAny<bool>(), It.IsAny<bool>()), Times.Once());
        }

        [Test]
        public void should_use_destination_path()
        {
            Subject.Execute(_command);

            Mocker.GetMock<IDiskTransferService>()
                  .Verify(v => v.TransferFolder(_command.SourcePath, _command.DestinationPath, TransferMode.Move), Times.Once());

            Mocker.GetMock<IBuildFileNames>()
                  .Verify(v => v.GetSeriesPath(It.IsAny<Series>(), null), Times.Never());
        }

        [Test]
        public void should_build_new_path_when_root_folder_is_provided()
        {
            var seriesFolder = "Series";
            var expectedPath = Path.Combine(_bulkCommand.DestinationRootFolder, seriesFolder);

            Mocker.GetMock<IBuildFileNames>()
                    .Setup(s => s.GetSeriesPath(It.IsAny<Series>(), null))
                    .Returns(expectedPath);

            Subject.Execute(_bulkCommand);

            Mocker.GetMock<IDiskTransferService>()
                  .Verify(v => v.TransferFolder(_bulkCommand.Series.First().SourcePath, expectedPath, TransferMode.Move), Times.Once());
        }

        [Test]
        public void should_skip_series_folder_if_it_does_not_exist_and_update_path_when_destination_exists()
        {
            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.FolderExists(_command.SourcePath))
                  .Returns(false);

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.FolderExists(_command.DestinationPath))
                  .Returns(true);

            Subject.Execute(_command);

            Mocker.GetMock<IDiskTransferService>()
                  .Verify(v => v.TransferFolder(_command.SourcePath, _command.DestinationPath, TransferMode.Move), Times.Never());

            Mocker.GetMock<IBuildFileNames>()
                  .Verify(v => v.GetSeriesFolder(It.IsAny<Series>(), null), Times.Never());

            Mocker.GetMock<ISeriesService>()
                  .Verify(v => v.UpdateSeries(It.Is<Series>(s => s.Path == _command.DestinationPath), It.IsAny<bool>(), It.IsAny<bool>()), Times.Once());
        }

        [Test]
        public void should_update_path_to_destination_if_neither_source_nor_destination_folder_exists()
        {
            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.FolderExists(It.IsAny<string>()))
                  .Returns(false);

            Subject.Execute(_command);

            ExceptionVerification.ExpectedWarns(1);

            Mocker.GetMock<IDiskTransferService>()
                  .Verify(v => v.TransferFolder(_command.SourcePath, _command.DestinationPath, TransferMode.Move), Times.Never());

            Mocker.GetMock<ISeriesService>()
                  .Verify(v => v.UpdateSeries(It.Is<Series>(s => s.Path == _command.DestinationPath && s.PendingPath == null), It.IsAny<bool>(), It.IsAny<bool>()), Times.Once());
        }

        [Test]
        public void should_update_path_to_destination_when_source_path_is_invalid()
        {
            _command.SourcePath = string.Empty;

            Subject.Execute(_command);

            ExceptionVerification.ExpectedWarns(1);

            Mocker.GetMock<ISeriesService>()
                  .Verify(v => v.UpdateSeries(It.Is<Series>(s => s.Path == _command.DestinationPath), It.IsAny<bool>(), It.IsAny<bool>()), Times.Once());
        }

        [Test]
        public void should_clear_pending_path_after_successful_move()
        {
            _series.PendingPath = _command.DestinationPath;

            Subject.Execute(_command);

            Mocker.GetMock<ISeriesService>()
                  .Verify(v => v.UpdateSeries(It.Is<Series>(s => s.PendingPath == null), It.IsAny<bool>(), It.IsAny<bool>()), Times.Once());
        }

        [Test]
        public void should_clear_pending_path_after_failed_move()
        {
            GivenFailedMove();
            _series.PendingPath = _command.DestinationPath;

            Subject.Execute(_command);

            ExceptionVerification.ExpectedErrors(1);

            Mocker.GetMock<ISeriesService>()
                  .Verify(v => v.UpdateSeries(It.Is<Series>(s => s.PendingPath == null), It.IsAny<bool>(), It.IsAny<bool>()), Times.Once());
        }

        [Test]
        public void should_clear_pending_path_when_already_at_destination()
        {
            _series.PendingPath = _command.DestinationPath;

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.FolderExists(It.IsAny<string>()))
                  .Returns(true);

            Subject.Execute(new MoveSeriesCommand
            {
                SeriesId = 1,
                SourcePath = _command.SourcePath,
                DestinationPath = _command.SourcePath
            });

            Mocker.GetMock<ISeriesService>()
                  .Verify(v => v.UpdateSeries(It.Is<Series>(s => s.PendingPath == null), It.IsAny<bool>(), It.IsAny<bool>()), Times.Once());
        }

        private Series GivenSharedFolderWithSibling()
        {
            var sibling = Builder<Series>.CreateNew()
                                         .With(s => s.Id = 2)
                                         .With(s => s.FranchiseId = 5)
                                         .With(s => s.Path = _command.SourcePath)
                                         .Build();

            _series.FranchiseId = 5;
            _series.PendingPath = null;
            sibling.PendingPath = null;
            _series.Path = _command.SourcePath;

            Mocker.GetMock<ISeriesService>()
                  .Setup(s => s.GetSeries(2))
                  .Returns(sibling);

            Mocker.GetMock<ISeriesService>()
                  .Setup(s => s.FindAllByPath(It.IsAny<string>()))
                  .Returns<string>(path => new List<Series> { _series, sibling }.Where(s => s.Path == path).ToList());

            return sibling;
        }

        [Test]
        public void should_move_shared_folder_once_and_update_every_entry_and_the_franchise()
        {
            var sibling = GivenSharedFolderWithSibling();

            Subject.Execute(_command);

            Mocker.GetMock<IDiskTransferService>()
                  .Verify(v => v.TransferFolder(_command.SourcePath, _command.DestinationPath, TransferMode.Move), Times.Once());

            Mocker.GetMock<ISeriesService>()
                  .Verify(v => v.UpdateSeries(It.Is<Series>(s => s.Id == sibling.Id && s.Path == _command.DestinationPath), It.IsAny<bool>(), It.IsAny<bool>()), Times.Once());

            Mocker.GetMock<ISeriesService>()
                  .Verify(v => v.UpdateSeries(It.Is<Series>(s => s.Id == _series.Id && s.Path == _command.DestinationPath), It.IsAny<bool>(), It.IsAny<bool>()), Times.Once());

            Mocker.GetMock<IFranchiseService>()
                  .Verify(v => v.MovePath(5, _command.SourcePath, _command.DestinationPath), Times.Once());
        }

        [Test]
        public void should_leave_sibling_entries_alone_when_the_shared_folder_move_fails()
        {
            var sibling = GivenSharedFolderWithSibling();

            GivenFailedMove();

            Subject.Execute(_command);

            ExceptionVerification.ExpectedErrors(1);

            Mocker.GetMock<ISeriesService>()
                  .Verify(v => v.UpdateSeries(It.Is<Series>(s => s.Id == sibling.Id), It.IsAny<bool>(), It.IsAny<bool>()), Times.Never());

            Mocker.GetMock<IFranchiseService>()
                  .Verify(v => v.MovePath(It.IsAny<int>(), It.IsAny<string>(), It.IsAny<string>()), Times.Never());
        }

        [Test]
        public void should_move_only_own_files_when_siblings_have_a_different_pending_destination()
        {
            var sibling = GivenSharedFolderWithSibling();
            var source = _command.SourcePath;
            var destinationA = _command.DestinationPath;
            var destinationB = @"C:\Test\TV3\Series".AsOsAgnostic();

            _series.PendingPath = destinationA;
            sibling.PendingPath = destinationB;

            Mocker.GetMock<IBuildFileNames>()
                  .Setup(b => b.GetUnmappedFolder(It.IsAny<Series>(), null))
                  .Returns("Unmapped");

            var fileA = Path.Combine(source, "Season 01", "A - S01E01.mkv");
            var fileB = Path.Combine(source, "Season 02", "B - S02E01.mkv");
            var subtitleB = Path.Combine(source, "Season 02", "B - S02E01.en.srt");
            var subtitleA = Path.Combine(source, "Season 01", "A - S01E01.en.srt");

            Mocker.GetMock<IMediaFileService>()
                  .Setup(m => m.GetFilesBySeries(_series.Id))
                  .Returns(new List<EpisodeFile> { new EpisodeFile { RelativePath = Path.Combine("Season 01", "A - S01E01.mkv") } });

            Mocker.GetMock<IMediaFileService>()
                  .Setup(m => m.GetFilesBySeries(sibling.Id))
                  .Returns(new List<EpisodeFile> { new EpisodeFile { RelativePath = Path.Combine("Season 02", "B - S02E01.mkv") } });

            Mocker.GetMock<IDiskProvider>().Setup(d => d.FileExists(It.IsAny<string>())).Returns(true);
            Mocker.GetMock<IDiskProvider>().Setup(d => d.GetFiles(Path.Combine(source, "Season 01"), false)).Returns(new[] { fileA, subtitleA });
            Mocker.GetMock<IDiskProvider>().Setup(d => d.GetFiles(Path.Combine(source, "Season 02"), false)).Returns(new[] { fileB, subtitleB });

            Subject.Execute(_command);

            Subject.Execute(new MoveSeriesCommand { SeriesId = sibling.Id, SourcePath = source, DestinationPath = destinationB });

            var transfer = Mocker.GetMock<IDiskTransferService>();

            // A leaves with its own files and their extras; B is then alone in the folder and takes what is left, so nothing is stranded
            transfer.Verify(t => t.TransferFolder(source, destinationA, TransferMode.Move), Times.Never());
            transfer.Verify(t => t.TransferFile(fileA, Path.Combine(destinationA, "Season 01", "A - S01E01.mkv"), TransferMode.Move), Times.Once());
            transfer.Verify(t => t.TransferFile(subtitleA, Path.Combine(destinationA, "Season 01", "A - S01E01.en.srt"), TransferMode.Move), Times.Once());
            transfer.Verify(t => t.TransferFile(fileB, It.IsAny<string>(), It.IsAny<TransferMode>()), Times.Never());
            transfer.Verify(t => t.TransferFolder(source, destinationB, TransferMode.Move), Times.Once());

            Mocker.GetMock<ISeriesService>()
                  .Verify(v => v.UpdateSeries(It.Is<Series>(s => s.Id == _series.Id && s.Path == destinationA), It.IsAny<bool>(), It.IsAny<bool>()), Times.Once());

            Mocker.GetMock<ISeriesService>()
                  .Verify(v => v.UpdateSeries(It.Is<Series>(s => s.Id == sibling.Id && s.Path == destinationB), It.IsAny<bool>(), It.IsAny<bool>()), Times.Once());

            Mocker.GetMock<IFranchiseService>()
                  .Verify(v => v.MovePath(5, source, destinationA), Times.Never());

            // B is alone in the folder at the end and takes the franchise folder with it
            Mocker.GetMock<IFranchiseService>()
                  .Verify(v => v.MovePath(5, source, destinationB), Times.Once());
        }

        [Test]
        public void should_leave_the_sibling_file_in_a_same_named_unmapped_folder_and_roll_back_on_failure()
        {
            var sibling = GivenSharedFolderWithSibling();
            var source = _command.SourcePath;
            var destination = _command.DestinationPath;

            _series.PendingPath = destination;
            sibling.PendingPath = @"C:\Test\TV3\Series".AsOsAgnostic();

            Mocker.GetMock<IBuildFileNames>()
                  .Setup(b => b.GetUnmappedFolder(It.IsAny<Series>(), null))
                  .Returns("Attack on Titan");

            var folder = Path.Combine(source, "Attack on Titan", "Season 01");
            var fileA = Path.Combine(folder, "A - S01E01.mkv");
            var fileA2 = Path.Combine(folder, "A - S01E02.mkv");
            var fileB = Path.Combine(folder, "B - S01E01.mkv");
            var subtitleB = Path.Combine(folder, "B - S01E01.en.srt");

            Mocker.GetMock<IMediaFileService>()
                  .Setup(m => m.GetFilesBySeries(_series.Id))
                  .Returns(new List<EpisodeFile>
                  {
                      new EpisodeFile { RelativePath = Path.Combine("Attack on Titan", "Season 01", "A - S01E01.mkv") },
                      new EpisodeFile { RelativePath = Path.Combine("Attack on Titan", "Season 01", "A - S01E02.mkv") }
                  });

            Mocker.GetMock<IMediaFileService>()
                  .Setup(m => m.GetFilesBySeries(sibling.Id))
                  .Returns(new List<EpisodeFile> { new EpisodeFile { RelativePath = Path.Combine("Attack on Titan", "Season 01", "B - S01E01.mkv") } });

            Mocker.GetMock<IDiskProvider>().Setup(d => d.FileExists(It.IsAny<string>())).Returns(true);
            Mocker.GetMock<IDiskProvider>().Setup(d => d.GetFiles(folder, false)).Returns(new[] { fileA, fileA2, fileB, subtitleB });

            // The second transfer fails: the first one has to go back
            Mocker.GetMock<IDiskTransferService>()
                  .Setup(t => t.TransferFile(fileA2, It.IsAny<string>(), TransferMode.Move))
                  .Throws(new InvalidOperationException("boom"));

            Subject.Execute(_command);

            var transfer = Mocker.GetMock<IDiskTransferService>();

            transfer.Verify(t => t.TransferFolder(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<TransferMode>()), Times.Never());
            transfer.Verify(t => t.TransferFile(fileB, It.IsAny<string>(), It.IsAny<TransferMode>()), Times.Never());
            transfer.Verify(t => t.TransferFile(subtitleB, It.IsAny<string>(), It.IsAny<TransferMode>()), Times.Never());
            transfer.Verify(t => t.TransferFile(Path.Combine(destination, "Attack on Titan", "Season 01", "A - S01E01.mkv"), fileA, TransferMode.Move), Times.Once());

            Mocker.GetMock<ISeriesService>()
                  .Verify(v => v.UpdateSeries(It.Is<Series>(s => s.Id == _series.Id && s.Path == source && s.PendingPath == null), It.IsAny<bool>(), It.IsAny<bool>()), Times.Once());

            ExceptionVerification.ExpectedErrors(1);
        }
    }
}
