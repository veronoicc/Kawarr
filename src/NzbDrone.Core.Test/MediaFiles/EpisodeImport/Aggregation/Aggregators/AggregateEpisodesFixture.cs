using System.Collections.Generic;
using System.Linq;
using FizzWare.NBuilder;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.MediaFiles.EpisodeImport.Aggregation.Aggregators;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Core.Tv;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.MediaFiles.EpisodeImport.Aggregation.Aggregators
{
    [TestFixture]
    public class AugmentEpisodesFixture : CoreTest<AggregateEpisodes>
    {
        private Series _series;

        [SetUp]
        public void Setup()
        {
            _series = Builder<Series>.CreateNew().Build();

            var augmenters = new List<Mock<IAggregateLocalEpisode>>
                             {
                                 new Mock<IAggregateLocalEpisode>()
                             };

            Mocker.GetMock<IParsingService>()
                  .Setup(s => s.ResolveEpisodes(It.IsAny<ParsedEpisodeInfo>(), _series, null, true))
                  .Returns(new FranchiseResolution { Entry = _series, Episodes = Builder<Episode>.CreateListOfSize(1).BuildList().ToList() });

            Mocker.SetConstant(augmenters.Select(c => c.Object));
        }

        [Test]
        public void should_not_use_folder_for_full_season()
        {
            var fileEpisodeInfo = Parser.Parser.ParseTitle("Series.Title.S01E01");
            var folderEpisodeInfo = Parser.Parser.ParseTitle("Series.Title.S01");
            var localEpisode = new LocalEpisode
                               {
                                   FileEpisodeInfo = fileEpisodeInfo,
                                   FolderEpisodeInfo = folderEpisodeInfo,
                                   Path = @"C:\Test\Unsorted TV\Series.Title.S01\Series.Title.S01E01.mkv".AsOsAgnostic(),
                                   Series = _series
                               };

            Subject.Aggregate(localEpisode, null);

            Mocker.GetMock<IParsingService>()
                  .Verify(v => v.ResolveEpisodes(fileEpisodeInfo, _series, null, true), Times.Once());
        }

        [Test]
        public void should_use_file_for_multi_season_folder_and_download_client_item()
        {
            var fileEpisodeInfo = Parser.Parser.ParseTitle("Series.Title.S02E03");
            var folderEpisodeInfo = Parser.Parser.ParseTitle("Series.Title.S01-S03");
            var localEpisode = new LocalEpisode
                               {
                                   FileEpisodeInfo = fileEpisodeInfo,
                                   FolderEpisodeInfo = folderEpisodeInfo,
                                   DownloadClientEpisodeInfo = folderEpisodeInfo,
                                   Path = @"C:\Test\Unsorted TV\Series.Title.S01-S03\Series.Title.S02E03.mkv".AsOsAgnostic(),
                                   Series = _series
                               };

            Subject.Aggregate(localEpisode, null);

            Mocker.GetMock<IParsingService>()
                  .Verify(v => v.ResolveEpisodes(fileEpisodeInfo, _series, null, true), Times.Once());
        }

        [Test]
        public void should_not_use_folder_when_it_contains_more_than_one_valid_video_file()
        {
            var fileEpisodeInfo = Parser.Parser.ParseTitle("Series.Title.S01E01");
            var folderEpisodeInfo = Parser.Parser.ParseTitle("Series.Title.S01");
            var localEpisode = new LocalEpisode
            {
                FileEpisodeInfo = fileEpisodeInfo,
                FolderEpisodeInfo = folderEpisodeInfo,
                Path = @"C:\Test\Unsorted TV\Series.Title.S01\Series.Title.S01E01.mkv".AsOsAgnostic(),
                Series = _series,
                OtherVideoFiles = true
            };

            Subject.Aggregate(localEpisode, null);

            Mocker.GetMock<IParsingService>()
                  .Verify(v => v.ResolveEpisodes(fileEpisodeInfo, _series, null, true), Times.Once());
        }

        [Test]
        public void should_not_use_folder_name_if_file_name_is_scene_name()
        {
            var fileEpisodeInfo = Parser.Parser.ParseTitle("Series.Title.S01E01");
            var folderEpisodeInfo = Parser.Parser.ParseTitle("Series.Title.S01E01");
            var localEpisode = new LocalEpisode
            {
                FileEpisodeInfo = fileEpisodeInfo,
                FolderEpisodeInfo = folderEpisodeInfo,
                Path = @"C:\Test\Unsorted TV\Series.Title.S01E01\Series.Title.S01E01.720p.HDTV-Kawarr.mkv".AsOsAgnostic(),
                Series = _series
            };

            Subject.Aggregate(localEpisode, null);

            Mocker.GetMock<IParsingService>()
                  .Verify(v => v.ResolveEpisodes(fileEpisodeInfo, _series, null, true), Times.Once());
        }

        [Test]
        public void should_use_folder_when_only_one_video_file()
        {
            var fileEpisodeInfo = Parser.Parser.ParseTitle("Series.Title.S01E01");
            var folderEpisodeInfo = Parser.Parser.ParseTitle("Series.Title.S01E01");
            var localEpisode = new LocalEpisode
            {
                FileEpisodeInfo = fileEpisodeInfo,
                FolderEpisodeInfo = folderEpisodeInfo,
                Path = @"C:\Test\Unsorted TV\Series.Title.S01E01\Series.Title.S01E01.mkv".AsOsAgnostic(),
                Series = _series
            };

            Subject.Aggregate(localEpisode, null);

            Mocker.GetMock<IParsingService>()
                  .Verify(v => v.ResolveEpisodes(folderEpisodeInfo, _series, null, true), Times.Once());
        }

        [Test]
        public void should_use_file_when_folder_is_absolute_and_file_is_not()
        {
            var fileEpisodeInfo = Parser.Parser.ParseTitle("Series.Title.S01E01");
            var folderEpisodeInfo = Parser.Parser.ParseTitle("Series.Title.01");
            var localEpisode = new LocalEpisode
                               {
                                   FileEpisodeInfo = fileEpisodeInfo,
                                   FolderEpisodeInfo = folderEpisodeInfo,
                                   Path = @"C:\Test\Unsorted TV\Series.Title.101\Series.Title.S01E01.mkv".AsOsAgnostic(),
                                   Series = _series
                               };

            Subject.Aggregate(localEpisode, null);

            Mocker.GetMock<IParsingService>()
                  .Verify(v => v.ResolveEpisodes(fileEpisodeInfo, _series, null, true), Times.Once());
        }

        [Test]
        public void should_use_special_info_when_not_null()
        {
            var fileEpisodeInfo = Parser.Parser.ParseTitle("S00E01");
            var specialEpisodeInfo = fileEpisodeInfo.JsonClone();

            var localEpisode = new LocalEpisode
                               {
                                   FileEpisodeInfo = fileEpisodeInfo,
                                   Path = @"C:\Test\TV\Series\Specials\S00E01.mkv".AsOsAgnostic(),
                                   Series = _series
                               };

            Mocker.GetMock<IParsingService>()
                  .Setup(s => s.ResolveEpisodes(fileEpisodeInfo, _series, null, true))
                  .Returns(new FranchiseResolution { Entry = _series });

            Mocker.GetMock<IParsingService>()
                  .Setup(s => s.ResolveEpisodes(specialEpisodeInfo, _series, null, true))
                  .Returns(new FranchiseResolution { Entry = _series });

            Mocker.GetMock<IParsingService>()
                  .Setup(s => s.ParseSpecialEpisodeTitle(fileEpisodeInfo, It.IsAny<string>(), _series))
                  .Returns(specialEpisodeInfo);

            Subject.Aggregate(localEpisode, null);

            Mocker.GetMock<IParsingService>()
                  .Verify(v => v.ResolveEpisodes(specialEpisodeInfo, _series, null, true), Times.Once());
        }

        [Test]
        public void should_flag_missing_sibling_entry_when_no_episodes_are_found()
        {
            var fileEpisodeInfo = Parser.Parser.ParseTitle("Series.Title.S01E01");
            var localEpisode = new LocalEpisode
                               {
                                   FileEpisodeInfo = fileEpisodeInfo,
                                   Path = @"C:\Test\Unsorted TV\Series.Title.S01E01.mkv".AsOsAgnostic(),
                                   Series = _series
                               };

            Mocker.GetMock<IParsingService>()
                  .Setup(s => s.ResolveEpisodes(fileEpisodeInfo, _series, null, true))
                  .Returns(new FranchiseResolution { Entry = _series, MissingSiblingAniDbId = 10944, MissingSiblingTitle = "Attack on Titan Season 2" });

            Subject.Aggregate(localEpisode, null);

            localEpisode.MissingSiblingAniDbId.Should().Be(10944);
            localEpisode.MissingSiblingTitle.Should().Be("Attack on Titan Season 2");
        }

        [Test]
        public void should_resolve_tracked_download_files_from_the_release_title()
        {
            var fileEpisodeInfo = Parser.Parser.ParseTitle("Series.Title.S01E01");
            var localEpisode = new LocalEpisode
                               {
                                   FileEpisodeInfo = fileEpisodeInfo,
                                   Path = @"C:\Test\Unsorted TV\Series.Title.S01E01.mkv".AsOsAgnostic(),
                                   Series = _series,
                                   GrabResolution = GrabResolutionMode.Title
                               };

            Mocker.GetMock<IParsingService>()
                  .Setup(s => s.ResolveGrabbedEpisodes(fileEpisodeInfo, _series, GrabResolutionMode.Title))
                  .Returns(new FranchiseResolution { Entry = _series, Episodes = Builder<Episode>.CreateListOfSize(2).BuildList().ToList() });

            Subject.Aggregate(localEpisode, null);

            localEpisode.Episodes.Should().HaveCount(2);
            Mocker.GetMock<IParsingService>().Verify(v => v.ResolveEpisodes(It.IsAny<ParsedEpisodeInfo>(), It.IsAny<Series>(), null, true), Times.Never());
        }

        [Test]
        public void should_not_fall_back_to_explicit_resolution_in_title_mode()
        {
            var fileEpisodeInfo = Parser.Parser.ParseTitle("Series.Title.S01E01");
            var localEpisode = new LocalEpisode
                               {
                                   FileEpisodeInfo = fileEpisodeInfo,
                                   Path = @"C:\Test\Unsorted TV\Series.Title.S01E01.mkv".AsOsAgnostic(),
                                   Series = _series,
                                   GrabResolution = GrabResolutionMode.Title
                               };

            Mocker.GetMock<IParsingService>()
                  .Setup(s => s.ResolveGrabbedEpisodes(fileEpisodeInfo, _series, GrabResolutionMode.Title))
                  .Returns(new FranchiseResolution { Entry = _series });

            Subject.Aggregate(localEpisode, null);

            localEpisode.Episodes.Should().BeEmpty();
            Mocker.GetMock<IParsingService>().Verify(v => v.ResolveEpisodes(It.IsAny<ParsedEpisodeInfo>(), It.IsAny<Series>(), null, true), Times.Never());
        }

        [Test]
        public void should_resolve_explicit_mode_through_the_grabbed_resolution()
        {
            var fileEpisodeInfo = Parser.Parser.ParseTitle("Series.Title.S01E01");
            var localEpisode = new LocalEpisode
                               {
                                   FileEpisodeInfo = fileEpisodeInfo,
                                   Path = @"C:\Test\Unsorted TV\Series.Title.S01E01.mkv".AsOsAgnostic(),
                                   Series = _series,
                                   GrabResolution = GrabResolutionMode.Explicit
                               };

            Mocker.GetMock<IParsingService>()
                  .Setup(s => s.ResolveGrabbedEpisodes(fileEpisodeInfo, _series, GrabResolutionMode.Explicit))
                  .Returns(new FranchiseResolution { Entry = _series, Episodes = new List<Episode> { new Episode { Id = 2005 } } });

            Subject.Aggregate(localEpisode, null);

            localEpisode.Episodes.Select(e => e.Id).Should().Equal(2005);
        }

        [TestCase(GrabResolutionMode.Title)]
        [TestCase(GrabResolutionMode.Explicit)]
        public void should_import_a_second_pass_file_into_the_sibling_entry_that_owns_it(GrabResolutionMode mode)
        {
            var sibling = new Series { Id = _series.Id + 1 };
            var fileEpisodeInfo = Parser.Parser.ParseTitle("Series.Title.S01E01");
            var localEpisode = new LocalEpisode
                               {
                                   FileEpisodeInfo = fileEpisodeInfo,
                                   Path = @"C:\Test\Unsorted TV\Series.Title.S01E01.mkv".AsOsAgnostic(),
                                   Series = _series,
                                   GrabResolution = mode,
                                   ResolveAcrossFranchise = true
                               };

            Mocker.GetMock<IParsingService>()
                  .Setup(s => s.ResolveBatchFileEpisodes(fileEpisodeInfo, _series))
                  .Returns(new FranchiseResolution { Entry = sibling, Episodes = new List<Episode> { new Episode { Id = 2005, SeriesId = sibling.Id } } });

            Subject.Aggregate(localEpisode, null);

            localEpisode.Series.Should().BeSameAs(sibling);
            localEpisode.ResolvedToSiblingEntry.Should().BeTrue();
            localEpisode.Episodes.Select(e => e.Id).Should().Equal(2005);
        }

        [Test]
        public void should_not_look_in_sibling_entries_on_the_first_pass()
        {
            var fileEpisodeInfo = Parser.Parser.ParseTitle("Series.Title.S01E01");
            var localEpisode = new LocalEpisode
                               {
                                   FileEpisodeInfo = fileEpisodeInfo,
                                   Path = @"C:\Test\Unsorted TV\Series.Title.S01E01.mkv".AsOsAgnostic(),
                                   Series = _series,
                                   GrabResolution = GrabResolutionMode.Title
                               };

            Mocker.GetMock<IParsingService>()
                  .Setup(s => s.ResolveGrabbedEpisodes(fileEpisodeInfo, _series, GrabResolutionMode.Title))
                  .Returns(new FranchiseResolution { Entry = _series });

            Subject.Aggregate(localEpisode, null);

            localEpisode.Episodes.Should().BeEmpty();
            Mocker.GetMock<IParsingService>().Verify(v => v.ResolveBatchFileEpisodes(It.IsAny<ParsedEpisodeInfo>(), It.IsAny<Series>()), Times.Never());
        }

        [Test]
        public void should_keep_the_chosen_entry_for_manual_overrides()
        {
            var fileEpisodeInfo = Parser.Parser.ParseTitle("Series.Title.S01E01");
            var localEpisode = new LocalEpisode
                               {
                                   FileEpisodeInfo = fileEpisodeInfo,
                                   Path = @"C:\Test\Unsorted TV\Series.Title.S01E01.mkv".AsOsAgnostic(),
                                   Series = _series,
                                   GrabResolution = GrabResolutionMode.Manual
                               };

            Mocker.GetMock<IParsingService>()
                  .Setup(s => s.ResolveGrabbedEpisodes(fileEpisodeInfo, _series, GrabResolutionMode.Manual))
                  .Returns(new FranchiseResolution { Entry = _series });

            Subject.Aggregate(localEpisode, null);

            localEpisode.Episodes.Should().BeEmpty();
            Mocker.GetMock<IParsingService>().Verify(v => v.ResolveBatchFileEpisodes(It.IsAny<ParsedEpisodeInfo>(), It.IsAny<Series>()), Times.Never());
        }

        [Test]
        public void should_resolve_every_file_across_the_franchise_on_the_second_pass()
        {
            var fileEpisodeInfo = Parser.Parser.ParseTitle("Series.Title.S01E01");
            var localEpisode = new LocalEpisode
                               {
                                   FileEpisodeInfo = fileEpisodeInfo,
                                   Path = @"C:\Test\Unsorted TV\Series.Title.S01E01.mkv".AsOsAgnostic(),
                                   Series = _series,
                                   GrabResolution = GrabResolutionMode.Explicit,
                                   ResolveAcrossFranchise = true
                               };

            Mocker.GetMock<IParsingService>()
                  .Setup(s => s.ResolveBatchFileEpisodes(fileEpisodeInfo, _series))
                  .Returns(new FranchiseResolution { Entry = _series, Episodes = new List<Episode> { new Episode { Id = 2005 } } });

            Subject.Aggregate(localEpisode, null);

            localEpisode.Episodes.Select(e => e.Id).Should().Equal(2005);
            localEpisode.Series.Should().BeSameAs(_series);
            Mocker.GetMock<IParsingService>().Verify(v => v.ResolveGrabbedEpisodes(It.IsAny<ParsedEpisodeInfo>(), It.IsAny<Series>(), It.IsAny<GrabResolutionMode>()), Times.Never());
        }
    }
}
