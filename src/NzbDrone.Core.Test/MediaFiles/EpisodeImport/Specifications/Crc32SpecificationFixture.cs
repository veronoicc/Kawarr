using System;
using System.IO;
using System.Text;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Cache;
using NzbDrone.Common.Disk;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.MediaFiles.EpisodeImport;
using NzbDrone.Core.MediaFiles.EpisodeImport.Specifications;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.MediaFiles.EpisodeImport.Specifications
{
    [TestFixture]
    public class Crc32SpecificationFixture : CoreTest<Crc32Specification>
    {
        // The file content is "123456789": CRC-32 CBF43926
        private LocalEpisode _localEpisode;

        [SetUp]
        public void Setup()
        {
            Mocker.SetConstant<ICacheManager>(new CacheManager());
            Mocker.GetMock<IConfigService>().SetupGet(c => c.VerifyCrc32OnImport).Returns(true);
            Mocker.GetMock<IDiskProvider>().Setup(d => d.OpenReadStream(It.IsAny<string>()))
                  .Returns(() => throw new InvalidOperationException("use GivenContent"));

            GivenFile("CBF43926");
        }

        private void GivenFile(string hash)
        {
            var path = $"/downloads/[Group] Title - 01 [{hash}].mkv";

            _localEpisode = new LocalEpisode
            {
                Path = path,
                FileEpisodeInfo = new ParsedEpisodeInfo { ReleaseHash = hash }
            };

            Mocker.GetMock<IDiskProvider>().Setup(d => d.GetFileSize(path)).Returns(9);
            Mocker.GetMock<IDiskProvider>().Setup(d => d.FileGetLastWrite(path)).Returns(new DateTime(2024, 1, 1));
            Mocker.GetMock<IDiskProvider>().Setup(d => d.OpenReadStream(path))
                  .Returns(() => OpenContent());
        }

        // OpenReadStream returns a FileStream; back it with a temp file holding the content
        private static FileStream OpenContent()
        {
            var file = Path.GetTempFileName();

            File.WriteAllBytes(file, Encoding.ASCII.GetBytes("123456789"));

            return new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.DeleteOnClose);
        }

        [TestCase("CBF43926")]
        [TestCase("cbf43926")]
        public void should_accept_matching_crc(string hash)
        {
            GivenFile(hash);

            Subject.IsSatisfiedBy(_localEpisode, null).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_reject_mismatch()
        {
            GivenFile("DEADBEEF");

            var result = Subject.IsSatisfiedBy(_localEpisode, null);

            result.Accepted.Should().BeFalse();
            result.Reason.Should().Be(ImportRejectionReason.Crc32Mismatch);
            result.Message.Should().Be("CRC32 mismatch (expected DEADBEEF, got CBF43926)");
        }

        [Test]
        public void should_skip_when_disabled()
        {
            GivenFile("DEADBEEF");
            Mocker.GetMock<IConfigService>().SetupGet(c => c.VerifyCrc32OnImport).Returns(false);

            Subject.IsSatisfiedBy(_localEpisode, null).Accepted.Should().BeTrue();
            Mocker.GetMock<IDiskProvider>().Verify(d => d.OpenReadStream(It.IsAny<string>()), Times.Never());
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("  ")]
        [TestCase("12345")]
        [TestCase("ZZZZZZZZ")]
        public void should_skip_without_usable_hash(string hash)
        {
            GivenFile("DEADBEEF");
            _localEpisode.FileEpisodeInfo.ReleaseHash = hash;
            _localEpisode.Path = $"/downloads/[Group] Title - 01 [{hash}].mkv";

            Subject.IsSatisfiedBy(_localEpisode, null).Accepted.Should().BeTrue();
            Mocker.GetMock<IDiskProvider>().Verify(d => d.OpenReadStream(It.IsAny<string>()), Times.Never());
        }

        [Test]
        public void should_skip_files_already_in_the_library()
        {
            GivenFile("DEADBEEF");
            _localEpisode.ExistingFile = true;

            Subject.IsSatisfiedBy(_localEpisode, null).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_not_apply_a_folder_hash_to_a_file_whose_name_lacks_it()
        {
            GivenFile("DEADBEEF");
            _localEpisode.FileEpisodeInfo.ReleaseHash = null;
            _localEpisode.ReleaseHash = "DEADBEEF";
            _localEpisode.Path = "/downloads/[Group] Title - 01.mkv";

            Subject.IsSatisfiedBy(_localEpisode, null).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_apply_a_download_hash_found_in_the_file_name()
        {
            GivenFile("DEADBEEF");
            _localEpisode.FileEpisodeInfo.ReleaseHash = null;
            _localEpisode.ReleaseHash = "DEADBEEF";

            Subject.IsSatisfiedBy(_localEpisode, null).Accepted.Should().BeFalse();
        }

        [Test]
        public void should_compute_the_hash_once_across_evaluations()
        {
            GivenFile("CBF43926");

            Subject.IsSatisfiedBy(_localEpisode, null).Accepted.Should().BeTrue();
            Subject.IsSatisfiedBy(_localEpisode, null).Accepted.Should().BeTrue();

            Mocker.GetMock<IDiskProvider>().Verify(d => d.OpenReadStream(_localEpisode.Path), Times.Once());
        }

        [Test]
        public void should_hash_again_when_the_file_changed()
        {
            GivenFile("CBF43926");

            Subject.IsSatisfiedBy(_localEpisode, null);
            Mocker.GetMock<IDiskProvider>().Setup(d => d.FileGetLastWrite(_localEpisode.Path)).Returns(new DateTime(2025, 1, 1));
            Subject.IsSatisfiedBy(_localEpisode, null);

            Mocker.GetMock<IDiskProvider>().Verify(d => d.OpenReadStream(_localEpisode.Path), Times.Exactly(2));
        }
    }
}
