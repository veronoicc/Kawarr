using System.Collections.Generic;
using System.IO;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Disk;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.Download;
using NzbDrone.Core.Extras.Others;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Core.Tv;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.Extras.Others
{
    [TestFixture]
    public class ImportBdExtrasFixture : CoreTest<OtherExtraService>
    {
        private const string NcOp = "[Group] Title - NCOP1 [BD 1080p].mkv";
        private const string Pv = "[Group] Title - PV02 [BD 1080p].mkv";

        private Series _series;
        private LocalEpisode _localEpisode;
        private string _source;
        private string _seriesFolder;
        private List<OtherExtraFile> _upserted;

        [SetUp]
        public void Setup()
        {
            _seriesFolder = @"C:\Test\TV\Title".AsOsAgnostic();
            _source = @"C:\Test\Unsorted\[Group] Title (BD)".AsOsAgnostic();
            _series = new Series { Id = 1, Path = _seriesFolder };
            _upserted = new List<OtherExtraFile>();

            _localEpisode = new LocalEpisode
            {
                Series = _series,
                Path = Path.Combine(_source, "[Group] Title - 01 [BD 1080p].mkv"),
                FolderEpisodeInfo = new ParsedEpisodeInfo()
            };

            var disk = Mocker.GetMock<IDiskProvider>();
            disk.Setup(s => s.GetParentFolder(_localEpisode.Path)).Returns(_source);
            disk.Setup(s => s.GetFiles(_source, true)).Returns(new[]
            {
                _localEpisode.Path,
                Path.Combine(_source, NcOp),
                Path.Combine(_source, Pv),
                Path.Combine(_source, "[Group] Title - 05 - The Bonus Round [BD 1080p].mkv"),
                Path.Combine(_source, "notes.nfo")
            });
            disk.Setup(s => s.GetFileSize(It.IsAny<string>())).Returns(10);

            Mocker.GetMock<IOtherExtraFileService>()
                  .Setup(s => s.Upsert(It.IsAny<OtherExtraFile>()))
                  .Callback<OtherExtraFile>(f => _upserted.Add(f));
        }

        private string Target(string folder, string name) => Path.Combine(_seriesFolder, folder, name);

        private void VerifyTransfer(string source, string target, Times times)
        {
            Mocker.GetMock<IDiskTransferService>()
                  .Verify(v => v.TransferFile(source, target, It.IsAny<TransferMode>(), true), times);
        }

        [Test]
        public void should_route_extras_and_trailers_into_their_folders()
        {
            Subject.ImportBdExtras(_localEpisode, true);

            VerifyTransfer(Path.Combine(_source, NcOp), Target("extras", NcOp), Times.Once());
            VerifyTransfer(Path.Combine(_source, Pv), Target("trailers", Pv), Times.Once());

            Mocker.GetMock<IDiskTransferService>()
                  .Verify(v => v.TransferFile(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<TransferMode>(), It.IsAny<bool>()), Times.Exactly(2));
        }

        [Test]
        public void should_own_the_rows_by_the_entry_without_an_episode_file()
        {
            Subject.ImportBdExtras(_localEpisode, true);

            _upserted.Should().HaveCount(2);
            _upserted.Should().OnlyContain(f => f.SeriesId == 1 && f.EpisodeFileId == null);
            _upserted.Should().Contain(f => f.RelativePath == Path.Combine("extras", NcOp));
            _upserted.Should().Contain(f => f.RelativePath == Path.Combine("trailers", Pv));
        }

        [Test]
        public void should_do_nothing_when_ignored()
        {
            Mocker.GetMock<IConfigService>().SetupGet(s => s.BdExtrasHandling).Returns(BdExtrasHandling.Ignore);

            Subject.ImportBdExtras(_localEpisode, true);

            Mocker.GetMock<IDiskTransferService>()
                  .Verify(v => v.TransferFile(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<TransferMode>(), It.IsAny<bool>()), Times.Never());
            _upserted.Should().BeEmpty();
        }

        [Test]
        public void should_skip_a_file_that_is_already_there_with_the_same_size()
        {
            var target = Target("extras", NcOp);
            Mocker.GetMock<IDiskProvider>().Setup(s => s.FileExists(target)).Returns(true);
            Mocker.GetMock<IOtherExtraFileService>()
                  .Setup(s => s.FindByPath(1, Path.Combine("extras", NcOp)))
                  .Returns(new OtherExtraFile { Id = 5, SeriesId = 1 });

            Subject.ImportBdExtras(_localEpisode, true);

            VerifyTransfer(Path.Combine(_source, NcOp), target, Times.Never());
            VerifyTransfer(Path.Combine(_source, NcOp), Target("extras", "[Group] Title - NCOP1 [BD 1080p] (1).mkv"), Times.Never());
            _upserted.Should().NotContain(f => f.RelativePath == Path.Combine("extras", NcOp));
        }

        [Test]
        public void should_add_a_suffix_instead_of_overwriting_a_file_with_a_different_size()
        {
            var target = Target("extras", NcOp);
            Mocker.GetMock<IDiskProvider>().Setup(s => s.FileExists(target)).Returns(true);
            Mocker.GetMock<IDiskProvider>().Setup(s => s.GetFileSize(target)).Returns(99);

            Subject.ImportBdExtras(_localEpisode, true);

            var suffixed = Target("extras", "[Group] Title - NCOP1 [BD 1080p] (1).mkv");
            VerifyTransfer(Path.Combine(_source, NcOp), suffixed, Times.Once());
            VerifyTransfer(Path.Combine(_source, NcOp), target, Times.Never());
            _upserted.Should().Contain(f => f.RelativePath == Path.Combine("extras", "[Group] Title - NCOP1 [BD 1080p] (1).mkv"));
        }

        [Test]
        public void should_add_a_suffix_when_the_file_belongs_to_another_entry()
        {
            var target = Target("extras", NcOp);
            Mocker.GetMock<IDiskProvider>().Setup(s => s.FileExists(target)).Returns(true);
            Mocker.GetMock<ISeriesService>()
                  .Setup(s => s.FindAllByPath(_seriesFolder))
                  .Returns(new List<Series> { _series, new Series { Id = 99, Path = _seriesFolder } });
            Mocker.GetMock<IOtherExtraFileService>()
                  .Setup(s => s.FindByPath(99, Path.Combine("extras", NcOp)))
                  .Returns(new OtherExtraFile { Id = 7, SeriesId = 99 });

            Subject.ImportBdExtras(_localEpisode, true);

            VerifyTransfer(Path.Combine(_source, NcOp), Target("extras", "[Group] Title - NCOP1 [BD 1080p] (1).mkv"), Times.Once());
            VerifyTransfer(Path.Combine(_source, NcOp), target, Times.Never());
        }

        [Test]
        public void should_not_look_at_the_folder_of_an_episode_without_its_own_download_folder()
        {
            _localEpisode.FolderEpisodeInfo = null;

            Subject.ImportBdExtras(_localEpisode, true);

            Mocker.GetMock<IDiskTransferService>()
                  .Verify(v => v.TransferFile(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<TransferMode>(), It.IsAny<bool>()), Times.Never());
        }

        [Test]
        public void should_import_when_the_download_output_path_is_a_directory()
        {
            _localEpisode.FolderEpisodeInfo = null;
            _localEpisode.DownloadItem = new DownloadClientItem { OutputPath = new OsPath(_source) };
            Mocker.GetMock<IDiskProvider>().Setup(s => s.FolderExists(_source)).Returns(true);

            Subject.ImportBdExtras(_localEpisode, true);

            VerifyTransfer(Path.Combine(_source, NcOp), Target("extras", NcOp), Times.Once());
        }

        [Test]
        public void should_not_import_when_the_download_output_path_is_a_file()
        {
            _localEpisode.FolderEpisodeInfo = null;
            _localEpisode.DownloadItem = new DownloadClientItem { OutputPath = new OsPath(_localEpisode.Path) };

            Subject.ImportBdExtras(_localEpisode, true);

            Mocker.GetMock<IDiskTransferService>()
                  .Verify(v => v.TransferFile(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<TransferMode>(), It.IsAny<bool>()), Times.Never());
        }

        [Test]
        public void should_find_extras_one_level_up_from_a_season_subfolder()
        {
            var seasonFolder = Path.Combine(_source, "Season 1");
            _localEpisode.Path = Path.Combine(seasonFolder, "[Group] Title - 01 [BD 1080p].mkv");

            Mocker.GetMock<IDiskProvider>().Setup(s => s.GetParentFolder(_localEpisode.Path)).Returns(seasonFolder);
            Mocker.GetMock<IDiskProvider>().Setup(s => s.GetParentFolder(seasonFolder)).Returns(_source);
            Mocker.GetMock<IDiskProvider>().Setup(s => s.GetFiles(seasonFolder, true)).Returns(new[] { _localEpisode.Path });

            Subject.ImportBdExtras(_localEpisode, true);

            VerifyTransfer(Path.Combine(_source, NcOp), Target("extras", NcOp), Times.Once());
        }

        [Test]
        public void should_set_permissions_on_the_target()
        {
            Subject.ImportBdExtras(_localEpisode, true);

            Mocker.GetMock<IMediaFileAttributeService>().Verify(v => v.SetFilePermissions(Target("extras", NcOp)), Times.Once());
            Mocker.GetMock<IMediaFileAttributeService>().Verify(v => v.SetFilePermissions(Path.Combine(_source, NcOp)), Times.Never());
        }
    }
}
