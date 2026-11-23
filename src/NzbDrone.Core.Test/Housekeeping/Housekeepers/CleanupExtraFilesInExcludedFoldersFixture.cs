using System.Collections.Generic;
using System.IO;
using System.Linq;
using Moq;
using NUnit.Framework;
using NzbDrone.Core.Extras.Files;
using NzbDrone.Core.Extras.Others;
using NzbDrone.Core.Housekeeping.Housekeepers;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.Test.Housekeeping.Housekeepers
{
    [TestFixture]
    public class CleanupExtraFilesInExcludedFoldersFixture : CoreTest<CleanupExtraFilesInExcludedFolders>
    {
        [Test]
        public void should_keep_bd_extras_owned_by_the_entry_and_delete_excluded_episode_extras()
        {
            var series = new Series { Id = 1, Path = Path.Combine(Path.GetTempPath(), "Title") };
            var bdExtra = new OtherExtraFile { Id = 1, SeriesId = 1, EpisodeFileId = null, RelativePath = Path.Combine("extras", "NCOP1.mkv") };
            var bdTrailer = new OtherExtraFile { Id = 2, SeriesId = 1, EpisodeFileId = null, RelativePath = Path.Combine("trailers", "PV02.mkv") };
            var excluded = new OtherExtraFile { Id = 3, SeriesId = 1, EpisodeFileId = 10, RelativePath = Path.Combine("extras", "S01E01.nfo") };
            var kept = new OtherExtraFile { Id = 4, SeriesId = 1, EpisodeFileId = 10, RelativePath = Path.Combine("Season 01", "S01E01.nfo") };

            Mocker.GetMock<ISeriesService>().Setup(s => s.GetAllSeries()).Returns(new List<Series> { series });
            Mocker.GetMock<IExtraFileRepository<OtherExtraFile>>()
                  .Setup(s => s.GetFilesBySeries(1))
                  .Returns(new List<OtherExtraFile> { bdExtra, bdTrailer, excluded, kept });

            // The real filter drops everything below extras/ and trailers/
            Mocker.GetMock<IDiskScanService>()
                  .Setup(s => s.FilterPaths(series.Path, It.IsAny<IEnumerable<string>>(), true))
                  .Returns<string, IEnumerable<string>, bool>((_, paths, _) => paths.Where(p => !p.Contains("extras") && !p.Contains("trailers")).ToList());

            Subject.Clean();

            Mocker.GetMock<IExtraFileRepository<OtherExtraFile>>()
                  .Verify(v => v.DeleteMany(It.Is<IEnumerable<int>>(ids => ids.SequenceEqual(new[] { 3 }))), Times.Once());
        }
    }
}
