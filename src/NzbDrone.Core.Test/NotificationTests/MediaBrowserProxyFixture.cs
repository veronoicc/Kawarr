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

        private List<HttpRequest> GivenPlayedPages(params string[] pages)
        {
            var sent = new List<HttpRequest>();

            Mocker.GetMock<IHttpClient>()
                  .Setup(c => c.Get<MediaBrowserItems>(It.IsAny<HttpRequest>()))
                  .Returns<HttpRequest>(r =>
                  {
                      sent.Add(r);

                      return new HttpResponse<MediaBrowserItems>(new HttpResponse(r, new HttpHeader(), pages[Math.Min(sent.Count, pages.Length) - 1]));
                  });

            return sent;
        }

        private static string Item(string path, string played) => $"{{\"Id\":\"{path}\",\"Path\":\"/{path}\",\"UserData\":{{\"Played\":true,\"LastPlayedDate\":\"{played}\"}}}}";

        [Test]
        public void should_ask_for_played_items_ordered_by_the_date_they_were_played()
        {
            var sent = GivenPlayedPages("{\"Items\":[" + Item("a", "2026-03-02T10:00:00Z") + "]}");
            _settings.UserId = "u1";

            Subject.GetPlayedItems(_settings, new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc));

            var url = Uri.UnescapeDataString(sent.Should().ContainSingle().Subject.Url.FullUri);
            url.Should().Contain("/Users/u1/Items?").And.Contain("isPlayed=true").And.Contain("enableUserData=true")
               .And.Contain("sortBy=DatePlayed").And.Contain("sortOrder=Descending").And.Contain("includeItemTypes=Episode,Movie");
            url.Should().NotContain("minDateLastSaved");
        }

        [Test]
        public void should_keep_items_played_since_the_cursor_and_stop_at_the_first_older_one()
        {
            var sent = GivenPlayedPages("{\"Items\":[" + Item("new", "2026-03-02T10:00:00Z") + "," + Item("old", "2026-02-28T10:00:00Z") + "," + Item("older", "2026-02-27T10:00:00Z") + "]}");

            var items = Subject.GetPlayedItems(_settings, new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc));

            items.Select(i => i.Id).Should().Equal("new");
            sent.Should().HaveCount(1);
        }

        [Test]
        public void should_page_until_an_older_item_or_a_short_page_is_found()
        {
            var full = "{\"Items\":[" + string.Join(",", Enumerable.Range(0, 100).Select(i => Item($"n{i}", "2026-03-02T10:00:00Z"))) + "]}";
            var sent = GivenPlayedPages(full, "{\"Items\":[" + Item("last", "2026-03-02T09:00:00Z") + "," + Item("old", "2026-02-01T00:00:00Z") + "]}");

            var items = Subject.GetPlayedItems(_settings, new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc));

            items.Should().HaveCount(101);
            sent.Should().HaveCount(2);
            Uri.UnescapeDataString(sent[1].Url.FullUri).Should().Contain("startIndex=100");
        }
    }
}
