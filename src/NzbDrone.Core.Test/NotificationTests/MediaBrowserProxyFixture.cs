using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Http;
using NzbDrone.Core.Notifications.Emby;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.NotificationTests
{
    [TestFixture]
    public class MediaBrowserProxyFixture : CoreTest<MediaBrowserProxy>
    {
        private readonly MediaBrowserSettings _settings = new() { Host = "jellyfin", ApiKey = "secret" };

        [Test]
        public void should_send_mediabrowser_token_header()
        {
            HttpRequest sent = null;

            Mocker.GetMock<IHttpClient>()
                  .Setup(c => c.Get<MediaBrowserItems>(It.IsAny<HttpRequest>()))
                  .Callback<HttpRequest>(r => sent = r)
                  .Returns<HttpRequest>(r => new HttpResponse<MediaBrowserItems>(new HttpResponse(r, new HttpHeader(), "{\"Items\":[{\"Id\":\"a\",\"Path\":\"/x\"}]}")));

            var items = Subject.GetLibraryItems(_settings);

            items.Should().ContainSingle().Which.Id.Should().Be("a");
            sent.Headers["Authorization"].Should().Be("MediaBrowser Token=\"secret\"");
            sent.Url.FullUri.Should().Contain("/Items?").And.Contain("includeItemTypes=Series").And.Contain("fields=Path");
        }

        [Test]
        public void should_retry_once_with_emby_token_header_on_401_without_logging_the_first_one()
        {
            var calls = 0;
            var authorization = "unset";
            string embyToken = null;
            HttpRequest first = null;

            Mocker.GetMock<IHttpClient>()
                  .Setup(c => c.Get<MediaBrowserItems>(It.IsAny<HttpRequest>()))
                  .Returns<HttpRequest>(r =>
                  {
                      if (++calls == 1)
                      {
                          first = r;
                          r.SuppressHttpErrorStatusCodes.Should().Contain(HttpStatusCode.Unauthorized);

                          return new HttpResponse<MediaBrowserItems>(new HttpResponse(r, new HttpHeader(), string.Empty, HttpStatusCode.Unauthorized));
                      }

                      authorization = r.Headers["Authorization"];
                      embyToken = r.Headers["X-Emby-Token"];

                      return new HttpResponse<MediaBrowserItems>(new HttpResponse(r, new HttpHeader(), "{\"Items\":[]}"));
                  });

            Subject.GetLibraryItems(_settings).Should().BeEmpty();

            calls.Should().Be(2);
            authorization.Should().BeNull();
            embyToken.Should().Be("secret");
            first.RateLimit.Should().Be(TimeSpan.FromMilliseconds(250));
            first.RateLimitKey.Should().Be("jellyfin-jellyfin");
        }

        [Test]
        public void should_chunk_ids_when_adding_to_a_collection()
        {
            var calls = new List<string>();

            Mocker.GetMock<IHttpClient>()
                  .Setup(c => c.Post(It.IsAny<HttpRequest>()))
                  .Returns<HttpRequest>(r =>
                  {
                      calls.Add(r.Url.FullUri);

                      return new HttpResponse(r, new HttpHeader(), string.Empty);
                  });

            Subject.AddToCollection(_settings, "c1", Enumerable.Range(0, 120).Select(i => i.ToString()));

            calls.Should().HaveCount(3);
        }
    }
}
