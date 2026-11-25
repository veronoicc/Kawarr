using System.Collections.Generic;
using System.IO;
using FizzWare.NBuilder;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Disk;
using NzbDrone.Core.Extras.Others;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Core.Tv;
using NzbDrone.Core.Tv.Events;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.MediaFiles.MediaFileDeletionService
{
    [TestFixture]
    public class SeriesDeletionInSharedFolderFixture : CoreTest<Core.MediaFiles.MediaFileDeletionService>
    {
        private string _sharedFolder;
        private Series _deleted;
        private Series _sibling;
        private EpisodeFile _deletedFile;
        private EpisodeFile _siblingFile;

        [SetUp]
        public void Setup()
        {
            _sharedFolder = @"C:\Test\TV\Attack on Titan".AsOsAgnostic();

            _deleted = Builder<Series>.CreateNew().With(s => s.Id = 2).With(s => s.Path = _sharedFolder).Build();
            _sibling = Builder<Series>.CreateNew().With(s => s.Id = 1).With(s => s.Path = _sharedFolder).Build();

            _deletedFile = new EpisodeFile { Id = 20, SeriesId = 2, RelativePath = Path.Combine("Season 02", "Attack on Titan - S02E01.mkv") };
            _siblingFile = new EpisodeFile { Id = 10, SeriesId = 1, RelativePath = Path.Combine("Season 01", "Attack on Titan - S01E01.mkv") };

            Mocker.GetMock<IMediaFileService>()
                  .Setup(s => s.GetFilesBySeries(2))
                  .Returns(new List<EpisodeFile> { _deletedFile });

            Mocker.GetMock<IMediaFileService>()
                  .Setup(s => s.GetFilesBySeries(1))
                  .Returns(new List<EpisodeFile> { _siblingFile });

            // Entry-owned BD extra (no episode file) is deleted with the entry, the shared Fonts/ has no rows
            Mocker.GetMock<IOtherExtraFileService>()
                  .Setup(s => s.GetFilesBySeries(It.IsAny<int>()))
                  .Returns(new List<OtherExtraFile>());

            Mocker.GetMock<IOtherExtraFileService>()
                  .Setup(s => s.GetFilesBySeries(2))
                  .Returns(new List<OtherExtraFile> { new OtherExtraFile { SeriesId = 2, RelativePath = Path.Combine("extras", "NCOP.mkv") } });
            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.FolderExists(_sharedFolder))
                  .Returns(true);

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.FileExists(It.IsAny<string>()))
                  .Returns(true);

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.GetParentFolder(It.IsAny<string>()))
                  .Returns<string>(path => Directory.GetParent(path).FullName);
        }

        private void GivenSeriesInLibrary(params Series[] series)
        {
            var paths = new Dictionary<int, string>();

            foreach (var s in series)
            {
                paths[s.Id] = s.Path;
            }

            Mocker.GetMock<ISeriesService>()
                  .Setup(s => s.GetAllSeriesPaths())
                  .Returns(paths);
        }

        [Test]
        public void should_only_delete_own_files_when_folder_shared()
        {
            GivenSeriesInLibrary(_deleted, _sibling);

            Subject.Handle(new SeriesDeletingEvent(new List<Series> { _deleted }, true));

            // The rows are gone and the folder is judged against the remaining entries
            GivenSeriesInLibrary(_sibling);

            Subject.HandleAsync(new SeriesDeletedEvent(new List<Series> { _deleted }, true, false));

            Mocker.GetMock<IRecycleBinProvider>()
                  .Verify(v => v.DeleteFile(Path.Combine(_sharedFolder, _deletedFile.RelativePath), It.IsAny<string>()), Times.Once());

            Mocker.GetMock<IRecycleBinProvider>()
                  .Verify(v => v.DeleteFile(Path.Combine(_sharedFolder, _siblingFile.RelativePath), It.IsAny<string>()), Times.Never());

            Mocker.GetMock<IMediaFileService>()
                  .Verify(v => v.Delete(_deletedFile, DeleteMediaFileReason.Manual), Times.Once());

            Mocker.GetMock<IMediaFileService>()
                  .Verify(v => v.Delete(_siblingFile, It.IsAny<DeleteMediaFileReason>()), Times.Never());

            Mocker.GetMock<IRecycleBinProvider>()
                  .Verify(v => v.DeleteFile(Path.Combine(_sharedFolder, "extras", "NCOP.mkv"), It.IsAny<string>()), Times.Once());

            Mocker.GetMock<IRecycleBinProvider>()
                  .Verify(v => v.DeleteFile(It.Is<string>(p => p.Contains("Fonts")), It.IsAny<string>()), Times.Never());

            Mocker.GetMock<IRecycleBinProvider>()
                  .Verify(v => v.DeleteFolder(It.IsAny<string>()), Times.Never());
        }

        [Test]
        public void should_keep_the_folder_of_a_series_that_contains_the_path_of_another()
        {
            var parent = Builder<Series>.CreateNew().With(s => s.Id = 3).With(s => s.Path = @"C:\Test\TV".AsOsAgnostic()).Build();

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.FolderExists(parent.Path))
                  .Returns(true);

            GivenSeriesInLibrary(_sibling);

            Subject.HandleAsync(new SeriesDeletedEvent(new List<Series> { parent }, true, false));

            Mocker.GetMock<IRecycleBinProvider>()
                  .Verify(v => v.DeleteFolder(It.IsAny<string>()), Times.Never());
        }

        [Test]
        public void should_delete_the_whole_folder_when_it_is_not_shared()
        {
            GivenSeriesInLibrary(_deleted);

            Subject.Handle(new SeriesDeletingEvent(new List<Series> { _deleted }, true));

            Mocker.GetMock<IMediaFileService>()
                  .Verify(v => v.Delete(It.IsAny<EpisodeFile>(), It.IsAny<DeleteMediaFileReason>()), Times.Never());

            GivenSeriesInLibrary();

            Subject.HandleAsync(new SeriesDeletedEvent(new List<Series> { _deleted }, true, false));

            Mocker.GetMock<IRecycleBinProvider>()
                  .Verify(v => v.DeleteFolder(_sharedFolder), Times.Once());
        }

        [Test]
        public void should_delete_the_whole_folder_when_every_entry_sharing_it_is_deleted()
        {
            GivenSeriesInLibrary(_deleted, _sibling);

            Subject.Handle(new SeriesDeletingEvent(new List<Series> { _deleted, _sibling }, true));

            Mocker.GetMock<IMediaFileService>()
                  .Verify(v => v.Delete(It.IsAny<EpisodeFile>(), It.IsAny<DeleteMediaFileReason>()), Times.Never());

            GivenSeriesInLibrary();

            // The recycle bin takes the folder away with the first of the two entries
            Mocker.GetMock<IRecycleBinProvider>()
                  .Setup(s => s.DeleteFolder(_sharedFolder))
                  .Callback(() => Mocker.GetMock<IDiskProvider>().Setup(d => d.FolderExists(_sharedFolder)).Returns(false));

            Subject.HandleAsync(new SeriesDeletedEvent(new List<Series> { _deleted, _sibling }, true, false));

            Mocker.GetMock<IRecycleBinProvider>()
                  .Verify(v => v.DeleteFolder(_sharedFolder), Times.Once());
        }

        [Test]
        public void should_not_touch_files_when_delete_files_is_off()
        {
            GivenSeriesInLibrary(_deleted, _sibling);

            Subject.Handle(new SeriesDeletingEvent(new List<Series> { _deleted }, false));
            Subject.HandleAsync(new SeriesDeletedEvent(new List<Series> { _deleted }, false, false));

            Mocker.GetMock<IRecycleBinProvider>()
                  .Verify(v => v.DeleteFile(It.IsAny<string>(), It.IsAny<string>()), Times.Never());

            Mocker.GetMock<IRecycleBinProvider>()
                  .Verify(v => v.DeleteFolder(It.IsAny<string>()), Times.Never());
        }
    }
}
