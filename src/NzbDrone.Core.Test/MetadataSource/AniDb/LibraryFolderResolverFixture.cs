using System.Collections.Generic;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.MetadataSource.AniDb;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.MetadataSource.AniDb
{
    [TestFixture]
    public class LibraryFolderResolverFixture : CoreTest<LibraryFolderResolver>
    {
        [TestCase("[Group] Shingeki no Kyojin (BD 1080p HEVC) [ABCD1234]", "Shingeki no Kyojin")]
        [TestCase("Shingeki.no.Kyojin.1080p.BluRay.x265", "Shingeki no Kyojin")]
        [TestCase("Sousou no Frieren (2023)", "Sousou no Frieren")]
        [TestCase("Attack on Titan - Complete [Dual Audio]", "Attack on Titan")]
        [TestCase("Shingeki no Kyojin [anidb-9541]", "anidb:9541")]
        [TestCase("[Group]", "[Group]")]
        public void should_clean_folder_name(string folder, string expected)
        {
            LibraryFolderResolver.CleanFolderName(folder).Should().Be(expected);
        }

        [Test]
        public void should_resolve_files_to_distinct_entries_by_exact_title()
        {
            Mocker.GetMock<IDiskScanService>()
                  .Setup(s => s.GetVideoFiles("/media/snk", true))
                  .Returns(new[]
                  {
                      "/media/snk/[Group] Shingeki no Kyojin - 01 [BD 1080p].mkv",
                      "/media/snk/[Group] Shingeki no Kyojin - 02 [BD 1080p].mkv",
                      "/media/snk/[Group] Shingeki no Kyojin 2 - 01 [BD 1080p].mkv",
                      "/media/snk/[Group] Unknown Show - 01 [BD 1080p].mkv"
                  });

            var titles = new List<AniDbTitle>
            {
                new AniDbTitle { AniDbId = 10944, Title = "Shingeki no Kyojin 2", CleanTitle = "shingekinokyojin2" },
                new AniDbTitle { AniDbId = 9541, Title = "Shingeki no Kyojin", CleanTitle = "shingekinokyojin" },
                new AniDbTitle { AniDbId = 1, Title = "Unrelated", CleanTitle = "unrelated" }
            };

            Mocker.GetMock<IAniDbTitlesService>()
                  .Setup(t => t.Search(It.IsAny<string>(), It.IsAny<int>()))
                  .Returns(titles);

            Subject.ResolveAniDbIds("/media/snk").Should().Equal(9541, 10944);
        }
    }
}
