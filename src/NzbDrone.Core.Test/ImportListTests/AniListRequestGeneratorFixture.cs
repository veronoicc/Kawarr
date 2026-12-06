using System;
using System.Text;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.ImportLists.AniList.List;

namespace NzbDrone.Core.Test.ImportListTests
{
    [TestFixture]
    public class AniListRequestGeneratorFixture
    {
        [Test]
        public void should_pace_requests_on_the_shared_anilist_key()
        {
            var generator = new AniListRequestGenerator { Settings = new AniListSettings { Username = "veronoi" } };

            var request = generator.GetRequest();

            request.HttpRequest.RateLimit.Should().Be(TimeSpan.FromMilliseconds(2000));
            request.HttpRequest.RateLimitKey.Should().Be("anilist");
        }

        [Test]
        public void should_request_completed_and_dropped_when_tracking()
        {
            var settings = new AniListSettings { Username = "veronoi" };

            var tracking = new AniListRequestGenerator { Settings = settings, TrackCompleted = true, TrackDropped = true }.GetRequest();
            var plain = new AniListRequestGenerator { Settings = settings }.GetRequest();

            var trackingBody = Encoding.UTF8.GetString(tracking.HttpRequest.ContentData);
            trackingBody.Should().Contain("COMPLETED").And.Contain("DROPPED");

            var plainBody = Encoding.UTF8.GetString(plain.HttpRequest.ContentData);
            plainBody.Should().NotContain("COMPLETED").And.NotContain("DROPPED");
        }
    }
}
