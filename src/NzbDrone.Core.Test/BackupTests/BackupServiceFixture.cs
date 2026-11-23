using System.IO;
using System.Text;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common;
using NzbDrone.Common.Disk;
using NzbDrone.Common.EnvironmentInfo;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Backup;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.BackupTests
{
    [TestFixture]
    public class BackupServiceFixture : CoreTest<BackupService>
    {
        private string _configPath;
        private string _databaseRestorePath;
        private string _extractPath;

        [SetUp]
        public void Setup()
        {
            Mocker.GetMock<IAppFolderInfo>().SetupGet(c => c.TempFolder).Returns(TempFolder);
            Mocker.GetMock<IAppFolderInfo>().SetupGet(c => c.AppDataFolder).Returns(@"C:\ProgramData\Kawarr".AsOsAgnostic());

            _configPath = Mocker.GetMock<IAppFolderInfo>().Object.GetConfigPath();
            _databaseRestorePath = Mocker.GetMock<IAppFolderInfo>().Object.GetDatabaseRestore();
            _extractPath = Path.Combine(TempFolder, "kawarr_backup_restore");

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.OpenReadStream(It.IsAny<string>()))
                  .Returns<string>(path => new FileStream(path, FileMode.Open, FileAccess.Read));
        }

        private string GivenFile(string fileName, string contents)
        {
            Directory.CreateDirectory(TempFolder);

            var path = Path.Combine(TempFolder, fileName);
            File.WriteAllText(path, contents, Encoding.ASCII);

            return path;
        }

        private string GivenSqliteDatabase(string fileName)
        {
            return GivenFile(fileName, "SQLite format 3\0" + new string('\0', 84));
        }

        private string GivenXmlFile(string fileName)
        {
            return GivenFile(fileName, "<Config><Port>8989</Port></Config>");
        }

        private void GivenExtractFolderExists()
        {
            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.FolderExists(_extractPath))
                  .Returns(true);
        }

        private void GivenZipContents(params string[] files)
        {
            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.GetFiles(_extractPath, false))
                  .Returns(files);
        }

        [Test]
        public void should_restore_uploaded_xml_as_config()
        {
            var path = GivenXmlFile("kawarr_backup_restore.xml");

            Subject.Restore(path);

            Mocker.GetMock<IDiskProvider>().Verify(v => v.MoveFile(path, _configPath, true), Times.Once());
            Mocker.GetMock<IDiskProvider>().Verify(v => v.MoveFile(It.IsAny<string>(), _databaseRestorePath, It.IsAny<bool>()), Times.Never());
        }

        [TestCase("<Config><Port>8989")]
        [TestCase("<Settings><Port>8989</Port></Settings>")]
        [TestCase("SQLite format 3")]
        public void should_not_restore_uploaded_xml_that_is_not_a_config_file(string contents)
        {
            var path = GivenFile("kawarr_backup_restore.xml", contents);

            Assert.Throws<RestoreBackupFailedException>(() => Subject.Restore(path));

            Mocker.GetMock<IDiskProvider>().Verify(v => v.MoveFile(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<bool>()), Times.Never());
        }

        [Test]
        public void should_restore_uploaded_sqlite_database()
        {
            var path = GivenSqliteDatabase("kawarr_backup_restore.db");

            Subject.Restore(path);

            Mocker.GetMock<IDiskProvider>().Verify(v => v.MoveFile(path, _databaseRestorePath, true), Times.Once());
        }

        [Test]
        public void should_not_restore_uploaded_database_that_is_not_sqlite()
        {
            var path = GivenXmlFile("kawarr_backup_restore.db");

            Assert.Throws<RestoreBackupFailedException>(() => Subject.Restore(path));

            Mocker.GetMock<IDiskProvider>().Verify(v => v.MoveFile(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<bool>()), Times.Never());
        }

        [Test]
        public void should_not_restore_empty_database()
        {
            var path = GivenFile("kawarr_backup_restore.db", "");

            Assert.Throws<RestoreBackupFailedException>(() => Subject.Restore(path));

            Mocker.GetMock<IDiskProvider>().Verify(v => v.MoveFile(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<bool>()), Times.Never());
        }

        [Test]
        public void should_restore_config_and_database_from_zip()
        {
            var config = GivenXmlFile("config.xml");
            var database = GivenSqliteDatabase("kawarr.db");

            GivenZipContents(config, database);

            Subject.Restore("kawarr_backup.zip");

            Mocker.GetMock<IDiskProvider>().Verify(v => v.MoveFile(config, _configPath, true), Times.Once());
            Mocker.GetMock<IDiskProvider>().Verify(v => v.MoveFile(database, _databaseRestorePath, true), Times.Once());
        }

        [TestCase("sonarr.db")]
        [TestCase("nzbdrone.db")]
        public void should_restore_legacy_named_database_from_zip(string databaseName)
        {
            var database = GivenSqliteDatabase(databaseName);

            GivenZipContents(database);

            Subject.Restore("kawarr_backup.zip");

            Mocker.GetMock<IDiskProvider>().Verify(v => v.MoveFile(database, _databaseRestorePath, true), Times.Once());
        }

        [TestCase("kawarr_backup_v1.0.0.1_2025.01.01_00.00.00.zip")]
        [TestCase("sonarr_backup_v4.0.0.1_2025.01.01_00.00.00.zip")]
        [TestCase("nzbdrone_backup_2024.zip")]
        public void should_match_current_and_legacy_backup_file_names(string fileName)
        {
            BackupService.BackupFileRegex.IsMatch(fileName).Should().BeTrue();
        }

        [Test]
        public void should_not_restore_database_from_zip_that_is_not_sqlite()
        {
            var database = GivenXmlFile("kawarr.db");

            GivenZipContents(database);

            Assert.Throws<RestoreBackupFailedException>(() => Subject.Restore("kawarr_backup.zip"));

            Mocker.GetMock<IDiskProvider>().Verify(v => v.MoveFile(It.IsAny<string>(), _databaseRestorePath, It.IsAny<bool>()), Times.Never());
        }

        [Test]
        public void should_not_restore_config_from_zip_when_database_is_not_sqlite()
        {
            var config = GivenXmlFile("config.xml");
            var database = GivenXmlFile("kawarr.db");

            GivenZipContents(config, database);

            Assert.Throws<RestoreBackupFailedException>(() => Subject.Restore("kawarr_backup.zip"));

            Mocker.GetMock<IDiskProvider>().Verify(v => v.MoveFile(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<bool>()), Times.Never());
        }

        [Test]
        public void should_not_restore_database_from_zip_when_config_is_invalid()
        {
            var config = GivenFile("config.xml", "not xml");
            var database = GivenSqliteDatabase("kawarr.db");

            GivenZipContents(config, database);

            Assert.Throws<RestoreBackupFailedException>(() => Subject.Restore("kawarr_backup.zip"));

            Mocker.GetMock<IDiskProvider>().Verify(v => v.MoveFile(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<bool>()), Times.Never());
        }

        [Test]
        public void should_delete_previously_extracted_files_before_extracting()
        {
            GivenExtractFolderExists();
            GivenZipContents(GivenSqliteDatabase("kawarr.db"));

            Mocker.GetMock<IArchiveService>()
                  .Setup(s => s.Extract("kawarr_backup.zip", _extractPath))
                  .Callback(() => Mocker.GetMock<IDiskProvider>().Verify(v => v.DeleteFolder(_extractPath, true), Times.Once()));

            Subject.Restore("kawarr_backup.zip");

            Mocker.GetMock<IArchiveService>().Verify(v => v.Extract("kawarr_backup.zip", _extractPath), Times.Once());
        }

        [Test]
        public void should_delete_extracted_files_when_restore_fails()
        {
            GivenZipContents(GivenXmlFile("kawarr.db"));

            Mocker.GetMock<IArchiveService>()
                  .Setup(s => s.Extract("kawarr_backup.zip", _extractPath))
                  .Callback(GivenExtractFolderExists);

            Assert.Throws<RestoreBackupFailedException>(() => Subject.Restore("kawarr_backup.zip"));

            Mocker.GetMock<IDiskProvider>().Verify(v => v.DeleteFolder(_extractPath, true), Times.Once());
        }
    }
}
