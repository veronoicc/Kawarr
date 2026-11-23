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
        [TestCase("[Group] Ore no Imouto ga Konna ni Kawaii Wake ga Nai (BD 1080p HEVC) [ABCD1234]", "Ore no Imouto ga Konna ni Kawaii Wake ga Nai")]
        [TestCase("Ore.no.Imouto.ga.Konna.ni.Kawaii.Wake.ga.Nai.1080p.BluRay.x265", "Ore no Imouto ga Konna ni Kawaii Wake ga Nai")]
        [TestCase("Sousou no Frieren (2023)", "Sousou no Frieren")]
        [TestCase("Oreimo - Complete [Dual Audio]", "Oreimo")]
        [TestCase("Ore no Imouto [anidb-7525]", "anidb:7525")]
        [TestCase("[Group]", "[Group]")]
        public void should_clean_folder_name(string folder, string expected)
        {
            LibraryFolderResolver.CleanFolderName(folder).Should().Be(expected);
        }

        [Test]
        public void should_resolve_files_to_distinct_entries_by_exact_title()
        {
            Mocker.GetMock<IDiskScanService>()
                  .Setup(s => s.GetVideoFiles("/media/oreimo", true))
                  .Returns(new[]
                  {
                      "/media/oreimo/[Group] Ore no Imouto ga Konna ni Kawaii Wake ga Nai - 01 [BD 1080p].mkv",
                      "/media/oreimo/[Group] Ore no Imouto ga Konna ni Kawaii Wake ga Nai - 02 [BD 1080p].mkv",
                      "/media/oreimo/[Group] Ore no Imouto ga Konna ni Kawaii Wake ga Nai 2 - 01 [BD 1080p].mkv",
                      "/media/oreimo/[Group] Unknown Show - 01 [BD 1080p].mkv"
                  });

            var titles = new List<AniDbTitle>
            {
                new AniDbTitle { AniDbId = 9134, Title = "Ore no Imouto ga Konna ni Kawaii Wake ga Nai 2", CleanTitle = "orenoimoutogakonnanikawaiiwakeganai2" },
                new AniDbTitle { AniDbId = 7525, Title = "Ore no Imouto ga Konna ni Kawaii Wake ga Nai", CleanTitle = "orenoimoutogakonnanikawaiiwakeganai" },
                new AniDbTitle { AniDbId = 1, Title = "Unrelated", CleanTitle = "unrelated" }
            };

            Mocker.GetMock<IAniDbTitlesService>()
                  .Setup(t => t.Search(It.IsAny<string>(), It.IsAny<int>()))
                  .Returns(titles);

            Subject.ResolveAniDbIds("/media/oreimo").Should().Equal(7525, 9134);
        }
    }
}
