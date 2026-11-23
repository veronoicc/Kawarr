using System;
using System.Collections.Generic;
using System.Net.Http;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Http;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.Notifications.Plex.Server;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.NotificationTests
{
    [TestFixture]
    public class PlexServerProxyFixture : CoreTest<PlexServerProxy>
    {
        private readonly PlexServerSettings _settings = new() { Host = "plex", AuthToken = "secret" };
        private List<HttpRequest> _sent;

        [SetUp]
        public void Setup()
        {
            _sent = new List<HttpRequest>();

            Mocker.GetMock<IConfigService>().SetupGet(c => c.PlexClientIdentifier).Returns("client");

            Mocker.GetMock<IHttpClient>()
                  .Setup(c => c.Execute(It.IsAny<HttpRequest>()))
                  .Returns<HttpRequest>(r =>
                  {
                      _sent.Add(r);

                      return new HttpResponse(r, new HttpHeader(), r.Method == HttpMethod.Post ? "{\"MediaContainer\":{\"Metadata\":[{\"ratingKey\":\"900\"}]}}" : string.Empty);
                  });
        }

        private static string Decoded(HttpRequest request) => Uri.UnescapeDataString(request.Url.FullUri);

        [Test]
        public void should_build_collection_uri_with_machine_id()
        {
            var id = Subject.CreateCollection(_settings, 3, 2, "Frieren", "machine1", new[] { "10", "11" });

            id.Should().Be("900");

            var request = _sent.Should().ContainSingle().Subject;

            request.Method.Should().Be(HttpMethod.Post);
            request.Url.Path.Should().Be("/library/collections");
            Decoded(request).Should()
                            .Contain("type=2")
                            .And.Contain("title=Frieren")
                            .And.Contain("smart=0")
                            .And.Contain("sectionId=3")
                            .And.Contain("uri=server://machine1/com.plexapp.plugins.library/library/metadata/10,11")
                            .And.Contain("X-Plex-Token=secret");
            request.RateLimit.Should().Be(TimeSpan.FromMilliseconds(250));
            request.RateLimitKey.Should().Be("plex-plex");
        }

        [Test]
        public void should_replace_playlist_on_change()
        {
            var id = Subject.ReplacePlaylist(_settings, "77", "Frieren — Release", "machine1", new[] { "5", "4" });

            id.Should().Be("900");
            _sent.Should().HaveCount(2);
            _sent[0].Method.Should().Be(HttpMethod.Delete);
            _sent[0].Url.Path.Should().Be("/playlists/77");
            _sent[1].Method.Should().Be(HttpMethod.Post);
            _sent[1].Url.Path.Should().Be("/playlists");
            Decoded(_sent[1]).Should()
                             .Contain("type=video")
                             .And.Contain("smart=0")
                             .And.Contain("uri=server://machine1/com.plexapp.plugins.library/library/metadata/5,4");
        }
    }
}
