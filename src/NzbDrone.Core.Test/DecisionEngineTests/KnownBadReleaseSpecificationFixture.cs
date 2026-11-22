using System.Collections.Generic;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Community;
using NzbDrone.Core.DecisionEngine;
using NzbDrone.Core.DecisionEngine.Specifications;
using NzbDrone.Core.Indexers;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.DecisionEngineTests
{
    [TestFixture]
    public class KnownBadReleaseSpecificationFixture : CoreTest<KnownBadReleaseSpecification>
    {
        private RemoteEpisode _remoteEpisode;

        [SetUp]
        public void Setup()
        {
            _remoteEpisode = new RemoteEpisode
            {
                ParsedEpisodeInfo = new ParsedEpisodeInfo { ReleaseGroup = "GoodGroup" },
                Release = new TorrentInfo
                {
                    Title = "[GoodGroup] Title - 01 [1080p]",
                    InfoHash = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa",
                    DownloadProtocol = DownloadProtocol.Torrent
                }
            };

            Mocker.GetMock<ICommunityDataService>()
                  .Setup(s => s.GetBadReleases())
                  .Returns(new BadReleaseList
                  {
                      Version = 1,
                      Groups = new List<string> { "BadGroup" },
                      TitlePatterns = new List<string> { "(unclosed", @"\bupscaled\b" },
                      InfoHashes = new List<string> { "0123456789ABCDEF0123456789ABCDEF01234567" }
                  });
        }

        [Test]
        public void should_reject_listed_group()
        {
            _remoteEpisode.ParsedEpisodeInfo.ReleaseGroup = "badgroup";

            var decision = Subject.IsSatisfiedBy(_remoteEpisode, new());

            decision.Accepted.Should().BeFalse();
            decision.Reason.Should().Be(DownloadRejectionReason.KnownBadRelease);
            decision.Message.Should().Be("Release is on the community bad-release list (release group badgroup)");
        }

        [Test]
        public void should_reject_title_pattern()
        {
            _remoteEpisode.Release.Title = "[GoodGroup] Title - 01 [Upscaled 1080p]";

            var decision = Subject.IsSatisfiedBy(_remoteEpisode, new());

            decision.Accepted.Should().BeFalse();
            decision.Reason.Should().Be(DownloadRejectionReason.KnownBadRelease);
            decision.Message.Should().StartWith("Release is on the community bad-release list (title matches ");
            ExceptionVerification.ExpectedWarns(1);
        }

        [Test]
        public void should_reject_info_hash()
        {
            ((TorrentInfo)_remoteEpisode.Release).InfoHash = "0123456789abcdef0123456789abcdef01234567";

            var decision = Subject.IsSatisfiedBy(_remoteEpisode, new());

            decision.Accepted.Should().BeFalse();
            decision.Message.Should().Be("Release is on the community bad-release list (info hash 0123456789abcdef0123456789abcdef01234567)");
        }

        [Test]
        public void should_accept_clean_release()
        {
            Subject.IsSatisfiedBy(_remoteEpisode, new()).Accepted.Should().BeTrue();
            ExceptionVerification.ExpectedWarns(1);
        }

        [Test]
        public void should_drop_pattern_that_times_out_and_log_once()
        {
            var list = new BadReleaseList { Version = 1, TitlePatterns = new List<string> { "(a+)+$" } };
            Mocker.GetMock<ICommunityDataService>().Setup(s => s.GetBadReleases()).Returns(list);
            _remoteEpisode.Release.Title = new string('a', 45) + "!";

            Subject.IsSatisfiedBy(_remoteEpisode, new()).Accepted.Should().BeTrue();
            Subject.IsSatisfiedBy(_remoteEpisode, new()).Accepted.Should().BeTrue();

            list.Patterns.Should().BeEmpty();
            ExceptionVerification.ExpectedWarns(1);
        }
    }
}
