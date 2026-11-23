using System.Collections.Generic;
using System.IO;
using FizzWare.NBuilder;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Disk;
using NzbDrone.Core.Extras.Files;
using NzbDrone.Core.Extras.Fonts;
using NzbDrone.Core.Extras.Subtitles;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Core.Tv;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.Extras.Fonts
{
    [TestFixture]
    public class FontImportServiceFixture : CoreTest<FontImportService>
    {
        private LocalEpisode _localEpisode;
        private string _source;
        private string _target;
        private string _font;
        private List<ExtraFile> _subtitle;

        [SetUp]
        public void Setup()
        {
            _source = @"C:\Test\Unsorted\Title".AsOsAgnostic();
            _target = Path.Combine(@"C:\Test\TV\Title".AsOsAgnostic(), "Fonts", "a.ttf");
            _font = Path.Combine(_source, "Fonts", "a.ttf");

            _localEpisode = Builder<LocalEpisode>.CreateNew()
                                                 .With(l => l.Series = new Series { Path = @"C:\Test\TV\Title".AsOsAgnostic() })
                                                 .With(l => l.Path = Path.Combine(_source, "Title - 01.mkv"))
                                                 .Build();

            _subtitle = new List<ExtraFile> { new SubtitleFile() };

            Mocker.GetMock<IDiskProvider>().Setup(s => s.GetParentFolder(_localEpisode.Path)).Returns(_source);
            Mocker.GetMock<IDiskProvider>().Setup(s => s.GetFiles(_source, true))
                  .Returns(new[] { _font, Path.Combine(_source, "Fonts", "readme.txt"), Path.Combine(_source, "other", "b.ttf") });
            Mocker.GetMock<IDiskProvider>().Setup(s => s.GetFileSize(It.IsAny<string>())).Returns(10);
        }

        [Test]
        public void should_copy_fonts_with_subtitles()
        {
            Subject.ImportFonts(_localEpisode, _subtitle, true);

            Mocker.GetMock<IDiskTransferService>().Verify(v => v.TransferFile(_font, _target, It.IsAny<TransferMode>(), true), Times.Once());
            Mocker.GetMock<IDiskTransferService>().Verify(v => v.TransferFile(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<TransferMode>(), It.IsAny<bool>()), Times.Once());
        }

        [Test]
        public void should_dedupe_existing_fonts()
        {
            Mocker.GetMock<IDiskProvider>().Setup(s => s.FileExists(_target)).Returns(true);

            Subject.ImportFonts(_localEpisode, _subtitle, true);

            Mocker.GetMock<IDiskTransferService>().Verify(v => v.TransferFile(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<TransferMode>(), It.IsAny<bool>()), Times.Never());
        }

        [Test]
        public void should_ignore_fonts_without_external_subtitles()
        {
            Subject.ImportFonts(_localEpisode, new List<ExtraFile>(), true);

            Mocker.GetMock<IDiskTransferService>().Verify(v => v.TransferFile(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<TransferMode>(), It.IsAny<bool>()), Times.Never());
        }
    }
}
