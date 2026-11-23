using System;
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
    }
}
