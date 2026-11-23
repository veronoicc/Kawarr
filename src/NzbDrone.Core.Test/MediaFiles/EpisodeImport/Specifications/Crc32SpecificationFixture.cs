using System.IO;
using System.Text;
using FluentAssertions;
using Moq;
using NUnit.Framework;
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
        // CRC-32 of "123456789"
        private const string Check = "CBF43926";

        private string _file;
        private LocalEpisode _localEpisode;

        [SetUp]
        public void Setup()
        {
            _file = Path.GetTempFileName();
            File.WriteAllBytes(_file, Encoding.ASCII.GetBytes("123456789"));

            _localEpisode = new LocalEpisode
            {
                Path = _file,
                FileEpisodeInfo = new ParsedEpisodeInfo { ReleaseHash = Check }
            };

            Mocker.GetMock<IConfigService>().SetupGet(c => c.VerifyCrc32OnImport).Returns(true);
            Mocker.GetMock<IDiskProvider>().Setup(d => d.OpenReadStream(_file)).Returns(() => File.OpenRead(_file));
        }

        [TearDown]
        public void TearDown()
        {
            File.Delete(_file);
        }

        [TestCase("CBF43926")]
        [TestCase("cbf43926")]
        public void should_accept_matching_crc(string hash)
        {
            _localEpisode.FileEpisodeInfo.ReleaseHash = hash;

            Subject.IsSatisfiedBy(_localEpisode, null).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_reject_mismatch()
        {
            _localEpisode.FileEpisodeInfo.ReleaseHash = "DEADBEEF";

            var result = Subject.IsSatisfiedBy(_localEpisode, null);

            result.Accepted.Should().BeFalse();
            result.Reason.Should().Be(ImportRejectionReason.Crc32Mismatch);
            result.Message.Should().Be("CRC32 mismatch (expected DEADBEEF, got CBF43926)");
        }

        [Test]
        public void should_skip_when_disabled()
        {
            _localEpisode.FileEpisodeInfo.ReleaseHash = "DEADBEEF";
            Mocker.GetMock<IConfigService>().SetupGet(c => c.VerifyCrc32OnImport).Returns(false);

            Subject.IsSatisfiedBy(_localEpisode, null).Accepted.Should().BeTrue();
            Mocker.GetMock<IDiskProvider>().Verify(d => d.OpenReadStream(It.IsAny<string>()), Times.Never());
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("12345")]
        [TestCase("ZZZZZZZZ")]
        public void should_skip_without_usable_hash(string hash)
        {
            _localEpisode.FileEpisodeInfo.ReleaseHash = hash;

            Subject.IsSatisfiedBy(_localEpisode, null).Accepted.Should().BeTrue();
            Mocker.GetMock<IDiskProvider>().Verify(d => d.OpenReadStream(It.IsAny<string>()), Times.Never());
        }

        [Test]
        public void should_skip_files_already_in_the_library()
        {
            _localEpisode.FileEpisodeInfo.ReleaseHash = "DEADBEEF";
            _localEpisode.ExistingFile = true;

            Subject.IsSatisfiedBy(_localEpisode, null).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_not_apply_a_folder_hash_to_one_file_of_many()
        {
            _localEpisode.FileEpisodeInfo.ReleaseHash = null;
            _localEpisode.ReleaseHash = "DEADBEEF";
            _localEpisode.OtherVideoFiles = true;

            Subject.IsSatisfiedBy(_localEpisode, null).Accepted.Should().BeTrue();
        }

        [Test]
        public void should_apply_a_download_hash_to_a_single_file()
        {
            _localEpisode.FileEpisodeInfo.ReleaseHash = null;
            _localEpisode.ReleaseHash = "DEADBEEF";

            Subject.IsSatisfiedBy(_localEpisode, null).Accepted.Should().BeFalse();
        }
    }
}
