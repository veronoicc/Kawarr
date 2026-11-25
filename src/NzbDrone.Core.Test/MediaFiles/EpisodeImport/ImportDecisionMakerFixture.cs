using System.Collections.Generic;
using System.Linq;
using FizzWare.NBuilder;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Core.Download;
using NzbDrone.Core.Download.TrackedDownloads;
using NzbDrone.Core.Languages;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.MediaFiles.EpisodeImport;
using NzbDrone.Core.MediaFiles.EpisodeImport.Aggregation;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Profiles.Qualities;
using NzbDrone.Core.Qualities;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Core.Tv;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.MediaFiles.EpisodeImport
{
    [TestFixture]
    public class ImportDecisionMakerFixture : CoreTest<ImportDecisionMaker>
    {
        private List<string> _videoFiles;
        private LocalEpisode _localEpisode;
        private Series _series;
        private QualityModel _quality;

        private Mock<IImportDecisionEngineSpecification> _pass1;
        private Mock<IImportDecisionEngineSpecification> _pass2;
        private Mock<IImportDecisionEngineSpecification> _pass3;

        private Mock<IImportDecisionEngineSpecification> _fail1;
        private Mock<IImportDecisionEngineSpecification> _fail2;
        private Mock<IImportDecisionEngineSpecification> _fail3;

        [SetUp]
        public void Setup()
        {
            Mocker.GetMock<IParsingService>()
                  .Setup(s => s.ParsePath(It.IsAny<string>()))
                  .Returns<string>(Parser.Parser.ParsePath);

            _pass1 = new Mock<IImportDecisionEngineSpecification>();
            _pass2 = new Mock<IImportDecisionEngineSpecification>();
            _pass3 = new Mock<IImportDecisionEngineSpecification>();

            _fail1 = new Mock<IImportDecisionEngineSpecification>();
            _fail2 = new Mock<IImportDecisionEngineSpecification>();
            _fail3 = new Mock<IImportDecisionEngineSpecification>();

            _pass1.Setup(c => c.IsSatisfiedBy(It.IsAny<LocalEpisode>(), It.IsAny<DownloadClientItem>())).Returns(ImportSpecDecision.Accept());
            _pass2.Setup(c => c.IsSatisfiedBy(It.IsAny<LocalEpisode>(), It.IsAny<DownloadClientItem>())).Returns(ImportSpecDecision.Accept());
            _pass3.Setup(c => c.IsSatisfiedBy(It.IsAny<LocalEpisode>(), It.IsAny<DownloadClientItem>())).Returns(ImportSpecDecision.Accept());

            _fail1.Setup(c => c.IsSatisfiedBy(It.IsAny<LocalEpisode>(), It.IsAny<DownloadClientItem>())).Returns(ImportSpecDecision.Reject(ImportRejectionReason.Unknown, "_fail1"));
            _fail2.Setup(c => c.IsSatisfiedBy(It.IsAny<LocalEpisode>(), It.IsAny<DownloadClientItem>())).Returns(ImportSpecDecision.Reject(ImportRejectionReason.Unknown, "_fail2"));
            _fail3.Setup(c => c.IsSatisfiedBy(It.IsAny<LocalEpisode>(), It.IsAny<DownloadClientItem>())).Returns(ImportSpecDecision.Reject(ImportRejectionReason.Unknown, "_fail3"));

            _series = Builder<Series>.CreateNew()
                                     .With(e => e.Path = @"C:\Test\Series".AsOsAgnostic())
                                     .With(e => e.QualityProfile = new QualityProfile { Items = Qualities.QualityFixture.GetDefaultQualities() })
                                     .Build();

            _quality = new QualityModel(Quality.DVD);

            _localEpisode = new LocalEpisode
            {
                Series = _series,
                Quality = _quality,
                Languages = new List<Language> { Language.Spanish },
                Episodes = new List<Episode> { new Episode() },
                Path = @"C:\Test\Unsorted\The.Office.S03E115.DVDRip.Spanish.XviD-OSiTV.avi"
            };

            GivenVideoFiles(new List<string> { @"C:\Test\Unsorted\The.Office.S03E115.DVDRip.Spanish.XviD-OSiTV.avi".AsOsAgnostic() });
        }

        private void GivenSpecifications(params Mock<IImportDecisionEngineSpecification>[] mocks)
        {
            Mocker.SetConstant(mocks.Select(c => c.Object));
        }

        private void GivenVideoFiles(IEnumerable<string> videoFiles)
        {
            _videoFiles = videoFiles.ToList();

            Mocker.GetMock<IMediaFileService>()
                  .Setup(c => c.FilterExistingFiles(_videoFiles, It.IsAny<Series>()))
                  .Returns(_videoFiles);
        }

        private void GivenAugmentationSuccess()
        {
            Mocker.GetMock<IAggregationService>()
                  .Setup(s => s.Augment(It.IsAny<LocalEpisode>(), It.IsAny<DownloadClientItem>()))
                  .Callback<LocalEpisode, DownloadClientItem>((localEpisode, downloadClientItem) =>
                  {
                      localEpisode.Episodes = _localEpisode.Episodes;
                  });
        }

        [Test]
        public void should_call_all_specifications()
        {
            var downloadClientItem = Builder<DownloadClientItem>.CreateNew().Build();
            GivenAugmentationSuccess();
            GivenSpecifications(_pass1, _pass2, _pass3, _fail1, _fail2, _fail3);

            Subject.GetImportDecisions(_videoFiles, _series, downloadClientItem, null, null, false, true);

            _fail1.Verify(c => c.IsSatisfiedBy(It.IsAny<LocalEpisode>(), downloadClientItem), Times.Once());
            _fail2.Verify(c => c.IsSatisfiedBy(It.IsAny<LocalEpisode>(), downloadClientItem), Times.Once());
            _fail3.Verify(c => c.IsSatisfiedBy(It.IsAny<LocalEpisode>(), downloadClientItem), Times.Once());
            _pass1.Verify(c => c.IsSatisfiedBy(It.IsAny<LocalEpisode>(), downloadClientItem), Times.Once());
            _pass2.Verify(c => c.IsSatisfiedBy(It.IsAny<LocalEpisode>(), downloadClientItem), Times.Once());
            _pass3.Verify(c => c.IsSatisfiedBy(It.IsAny<LocalEpisode>(), downloadClientItem), Times.Once());
        }

        [Test]
        public void should_return_rejected_if_single_specs_fail()
        {
            GivenSpecifications(_fail1);

            var result = Subject.GetImportDecisions(_videoFiles, _series);

            result.Single().Approved.Should().BeFalse();
        }

        [Test]
        public void should_return_rejected_if_one_of_specs_fail()
        {
            GivenSpecifications(_pass1, _fail1, _pass2, _pass3);

            var result = Subject.GetImportDecisions(_videoFiles, _series);

            result.Single().Approved.Should().BeFalse();
        }

        [Test]
        public void should_return_approved_if_all_specs_pass()
        {
            GivenAugmentationSuccess();
            GivenSpecifications(_pass1, _pass2, _pass3);

            var result = Subject.GetImportDecisions(_videoFiles, _series);

            result.Single().Approved.Should().BeTrue();
        }

        [Test]
        public void should_use_multi_season_pack_release_type_from_download_client_item()
        {
            GivenAugmentationSuccess();
            GivenSpecifications(_pass1);

            var downloadClientItemInfo = Parser.Parser.ParseTitle("Series.Title.S01-S03.1080p.BluRay.x264-RlsGrp");

            var result = Subject.GetImportDecisions(_videoFiles, _series, new DownloadClientItem(), downloadClientItemInfo, null, true);

            result.Single().LocalEpisode.ReleaseType.Should().Be(ReleaseType.MultiSeasonPack);
            result.Single().LocalEpisode.ToEpisodeFile().ReleaseType.Should().Be(ReleaseType.MultiSeasonPack);
        }

        [Test]
        public void should_have_same_number_of_rejections_as_specs_that_failed()
        {
            GivenAugmentationSuccess();
            GivenSpecifications(_pass1, _pass2, _pass3, _fail1, _fail2, _fail3);

            var result = Subject.GetImportDecisions(_videoFiles, _series);
            result.Single().Rejections.Should().HaveCount(3);
        }

        [Test]
        public void should_carry_the_grab_resolution_mode_to_files_of_the_grabbed_entry()
        {
            GivenSpecifications(_pass1);

            var item = new DownloadClientItem { DownloadId = "abc" };
            var flags = new List<GrabResolutionMode?>();

            Mocker.GetMock<ITrackedDownloadService>()
                  .Setup(s => s.Find("abc"))
                  .Returns(new TrackedDownload { RemoteEpisode = new RemoteEpisode { Series = _series, ResolutionMode = GrabResolutionMode.Explicit } });

            Mocker.GetMock<IAggregationService>()
                  .Setup(s => s.Augment(It.IsAny<LocalEpisode>(), It.IsAny<DownloadClientItem>()))
                  .Callback<LocalEpisode, DownloadClientItem>((localEpisode, _) =>
                  {
                      flags.Add(localEpisode.GrabResolution);
                      localEpisode.Episodes = _localEpisode.Episodes;
                  });

            Subject.GetImportDecisions(_videoFiles, _series, item, null, null, false, true);
            Subject.GetImportDecisions(_videoFiles, new Series { Id = _series.Id + 1, Path = _series.Path }, item, null, null, false, false);

            flags.Should().Equal(GrabResolutionMode.Explicit, null);
        }

        [Test]
        public void should_reject_file_of_entry_not_in_library()
        {
            GivenSpecifications(_pass1);

            Mocker.GetMock<IAggregationService>()
                  .Setup(s => s.Augment(It.IsAny<LocalEpisode>(), It.IsAny<DownloadClientItem>()))
                  .Callback<LocalEpisode, DownloadClientItem>((localEpisode, _) =>
                  {
                      localEpisode.Episodes = new List<Episode>();
                      localEpisode.MissingSiblingAniDbId = 10944;
                      localEpisode.MissingSiblingTitle = "Attack on Titan Season 2";
                  });

            var result = Subject.GetImportDecisions(_videoFiles, _series).Single();

            result.Approved.Should().BeFalse();
            result.Rejections.Should().ContainSingle(r => r.Reason == ImportRejectionReason.EntryNotInLibrary && r.Message == "Entry not in library: Attack on Titan Season 2 (add it?)");
        }

        [Test]
        public void should_reject_files_for_missing_sibling_entry()
        {
            GivenSpecifications(_pass1);
            GivenTrackedDownload(GrabResolutionMode.Explicit);

            Mocker.GetMock<IAggregationService>()
                  .Setup(s => s.Augment(It.IsAny<LocalEpisode>(), It.IsAny<DownloadClientItem>()))
                  .Callback<LocalEpisode, DownloadClientItem>((localEpisode, _) =>
                  {
                      if (localEpisode.Path.EndsWith("01.mkv"))
                      {
                          localEpisode.Episodes = new List<Episode> { new Episode { Id = 1 } };
                          return;
                      }

                      // Entry 2 is not in the library: its files carry only the missing-sibling marker
                      localEpisode.Episodes = new List<Episode>();
                      localEpisode.MissingSiblingAniDbId = 2;
                      localEpisode.MissingSiblingTitle = "Title Season 2";
                  });

            var files = GivenBatchFiles();
            var decisions = Subject.GetImportDecisions(files, _series, new DownloadClientItem { DownloadId = "abc" }, null, null, false, true);

            decisions.Single(d => d.LocalEpisode.Path.EndsWith("01.mkv")).Approved.Should().BeTrue();
            decisions.Single(d => d.LocalEpisode.Path.EndsWith("13.mkv")).Rejections.Should()
                     .ContainSingle(r => r.Reason == ImportRejectionReason.EntryNotInLibrary && r.Message == "Entry not in library: Title Season 2 (add it?)");
        }

        [Test]
        public void should_import_batch_files_into_their_own_entries()
        {
            GivenSpecifications(_pass1);
            GivenTrackedDownload(GrabResolutionMode.Explicit);

            var sibling = new Series { Id = _series.Id + 1, Path = _series.Path };

            // Resolved inside the grabbed entry both files claim the same episode; across the franchise each lands in its own entry
            Mocker.GetMock<IAggregationService>()
                  .Setup(s => s.Augment(It.IsAny<LocalEpisode>(), It.IsAny<DownloadClientItem>()))
                  .Callback<LocalEpisode, DownloadClientItem>((localEpisode, _) =>
                  {
                      var first = localEpisode.Path.EndsWith("01.mkv");

                      if (!localEpisode.ResolveAcrossFranchise)
                      {
                          localEpisode.Episodes = new List<Episode> { new Episode { Id = 5 } };
                          return;
                      }

                      localEpisode.Episodes = new List<Episode> { new Episode { Id = first ? 105 : 205 } };
                      localEpisode.Series = first ? _series : sibling;
                  });

            var decisions = Subject.GetImportDecisions(GivenBatchFiles(), _series, new DownloadClientItem { DownloadId = "abc" }, null, null, false, true);

            decisions.Should().HaveCount(2);
            decisions.Single(d => d.LocalEpisode.Path.EndsWith("01.mkv")).LocalEpisode.Series.Should().BeSameAs(_series);
            decisions.Single(d => d.LocalEpisode.Path.EndsWith("13.mkv")).LocalEpisode.Series.Should().BeSameAs(sibling);
            decisions.Should().OnlyContain(d => d.Approved);
        }

        [Test]
        public void should_not_resolve_across_franchise_when_files_do_not_collide()
        {
            GivenSpecifications(_pass1);
            GivenTrackedDownload(GrabResolutionMode.Explicit);

            var passes = new List<bool>();
            var next = 0;

            Mocker.GetMock<IAggregationService>()
                  .Setup(s => s.Augment(It.IsAny<LocalEpisode>(), It.IsAny<DownloadClientItem>()))
                  .Callback<LocalEpisode, DownloadClientItem>((localEpisode, _) =>
                  {
                      passes.Add(localEpisode.ResolveAcrossFranchise);
                      localEpisode.Episodes = new List<Episode> { new Episode { Id = ++next } };
                  });

            Subject.GetImportDecisions(GivenBatchFiles(), _series, new DownloadClientItem { DownloadId = "abc" }, null, null, false, true);

            passes.Should().Equal(false, false);
        }

        private void GivenTrackedDownload(GrabResolutionMode mode)
        {
            Mocker.GetMock<ITrackedDownloadService>()
                  .Setup(s => s.Find("abc"))
                  .Returns(new TrackedDownload { RemoteEpisode = new RemoteEpisode { Series = _series, ResolutionMode = mode } });
        }

        private List<string> GivenBatchFiles()
        {
            GivenVideoFiles(new List<string>
            {
                @"C:\Test\Unsorted\[Group] Title - 01.mkv".AsOsAgnostic(),
                @"C:\Test\Unsorted\[Group] Title - 13.mkv".AsOsAgnostic()
            });

            return _videoFiles;
        }

        [Test]
        public void should_skip_unparsed_bd_extras_and_import_episodes_named_like_them()
        {
            GivenSpecifications(_pass1);
            GivenAugmentationSuccess();

            GivenVideoFiles(new List<string>
            {
                @"C:\Test\Unsorted\[Group] Title - NCOP1 [BD 1080p].mkv".AsOsAgnostic(),
                @"C:\Test\Unsorted\[Group] Title - 05 - The Bonus Round.mkv".AsOsAgnostic(),
                @"C:\Test\Unsorted\Attack on Titan - S01E05 - Today's Menu [Bluray-1080p][Group].mkv".AsOsAgnostic()
            });

            var decisions = Subject.GetImportDecisions(_videoFiles, _series);

            decisions.Should().HaveCount(2);
            decisions.Should().NotContain(d => d.LocalEpisode.Path.Contains("NCOP1"));
            decisions.Should().OnlyContain(d => d.Approved);
        }

        [Test]
        public void should_not_offer_a_numbered_bd_extra_as_an_episode()
        {
            GivenSpecifications(_pass1);
            GivenAugmentationSuccess();

            GivenVideoFiles(new List<string>
            {
                @"C:\Test\Unsorted\[Group] Title - 01 [BD 1080p].mkv".AsOsAgnostic(),
                @"C:\Test\Unsorted\[Group] Title - NCOP 01 [BD 1080p].mkv".AsOsAgnostic()
            });

            var decisions = Subject.GetImportDecisions(_videoFiles, _series);

            decisions.Should().ContainSingle().Which.LocalEpisode.Path.Should().Contain("Title - 01");
        }

        [Test]
        public void should_not_blowup_the_process_due_to_failed_parse()
        {
            GivenSpecifications(_pass1);

            Mocker.GetMock<IAggregationService>()
                  .Setup(c => c.Augment(It.IsAny<LocalEpisode>(), It.IsAny<DownloadClientItem>()))
                  .Throws<TestException>();

            _videoFiles = new List<string>
                {
                    "The.Office.S03E115.DVDRip.XviD-OSiTV",
                    "The.Office.S03E115.DVDRip.XviD-OSiTV",
                    "The.Office.S03E115.DVDRip.XviD-OSiTV"
                };

            GivenVideoFiles(_videoFiles);

            Subject.GetImportDecisions(_videoFiles, _series);

            Mocker.GetMock<IAggregationService>()
                  .Verify(c => c.Augment(It.IsAny<LocalEpisode>(), It.IsAny<DownloadClientItem>()), Times.Exactly(_videoFiles.Count));

            ExceptionVerification.ExpectedErrors(3);
        }

        public void should_not_throw_if_episodes_are_not_found()
        {
            GivenSpecifications(_pass1);

            _videoFiles = new List<string>
                {
                    "The.Office.S03E115.DVDRip.XviD-OSiTV",
                    "The.Office.S03E115.DVDRip.XviD-OSiTV",
                    "The.Office.S03E115.DVDRip.XviD-OSiTV"
                };

            GivenVideoFiles(_videoFiles);

            var decisions = Subject.GetImportDecisions(_videoFiles, _series);

            Mocker.GetMock<IAggregationService>()
                  .Verify(c => c.Augment(It.IsAny<LocalEpisode>(), It.IsAny<DownloadClientItem>()), Times.Exactly(_videoFiles.Count));

            decisions.Should().HaveCount(3);
            decisions.First().Rejections.Should().NotBeEmpty();
        }

        [Test]
        public void should_return_a_decision_when_exception_is_caught()
        {
            Mocker.GetMock<IAggregationService>()
                  .Setup(c => c.Augment(It.IsAny<LocalEpisode>(), It.IsAny<DownloadClientItem>()))
                  .Throws<TestException>();

            _videoFiles = new List<string>
                {
                    "The.Office.S03E115.DVDRip.XviD-OSiTV"
                };

            GivenVideoFiles(_videoFiles);

            Subject.GetImportDecisions(_videoFiles, _series).Should().HaveCount(1);

            ExceptionVerification.ExpectedErrors(1);
        }
    }
}
