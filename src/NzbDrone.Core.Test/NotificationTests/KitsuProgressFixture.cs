using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Text;
using FluentAssertions;
using Moq;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using NzbDrone.Common.Http;
using NzbDrone.Core.MetadataSource.Mappings;
using NzbDrone.Core.Notifications;
using NzbDrone.Core.Notifications.KitsuProgress;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Core.Tv;
using KitsuProgressNotification = NzbDrone.Core.Notifications.KitsuProgress.KitsuProgress;

namespace NzbDrone.Core.Test.NotificationTests
{
    [TestFixture]
    public class KitsuProgressFixture : CoreTest<KitsuProgressNotification>
    {
        private readonly List<HttpRequest> _requests = new();
        private string _entries;
        private Series _series;

        [SetUp]
        public void Setup()
        {
            _requests.Clear();
            _entries = @"[{""id"":""555"",""attributes"":{""progress"":2,""status"":""current""}}]";
            _series = new Series { AniDbId = 10, Title = "Attack on Titan", EpisodeCount = 12 };

            Subject.Definition = new NotificationDefinition { Settings = new KitsuProgressSettings { Username = "me@example.test", Password = "p&ss" } };
            Mocker.GetMock<IAnimeMappingService>().Setup(m => m.FindByAniDbId(10)).Returns(new AnimeIdMapping { AniDbId = 10, KitsuId = 5487 });

            Mocker.GetMock<IHttpClient>()
                  .Setup(c => c.Execute(It.IsAny<HttpRequest>()))
                  .Returns<HttpRequest>(r =>
                  {
                      _requests.Add(r);

                      var url = Uri.UnescapeDataString(r.Url.ToString());
                      var content = url.Contains("/oauth/token") ? @"{""access_token"":""kitsu-tok""}"
                          : url.Contains("/edge/users") ? @"{""data"":[{""id"":""99""}]}"
                          : r.Method == HttpMethod.Get ? $@"{{""data"":{_entries}}}"
                          : "{}";

                      return new HttpResponse(r, new HttpHeader(), content, HttpStatusCode.OK);
                  });
        }

        private JObject Body(int index) => JObject.Parse(Encoding.UTF8.GetString(_requests[index].ContentData));

        [Test]
        public void should_sign_in_with_the_password_grant()
        {
            Subject.UpdateProgress(_series, 3, false);

            _requests[0].Method.Should().Be(HttpMethod.Post);
            _requests[0].Url.ToString().Should().Contain("https://kitsu.io/api/oauth/token");
            Encoding.UTF8.GetString(_requests[0].ContentData).Should().Be("grant_type=password&username=me%40example.test&password=p%26ss");
            _requests[1].Headers["Authorization"].Should().Be("Bearer kitsu-tok");
            _requests[1].RateLimitKey.Should().Be("kitsu");
        }

        [Test]
        public void should_patch_the_library_entry_with_progress_and_status()
        {
            Subject.UpdateProgress(_series, 3, false);

            _requests.Should().HaveCount(4);
            Uri.UnescapeDataString(_requests[2].Url.ToString()).Should().Contain("/edge/library-entries?filter[user_id]=99&filter[animeId]=5487");

            var patch = _requests[3];
            patch.Method.Should().Be(HttpMethod.Patch);
            patch.Url.ToString().Should().EndWith("/edge/library-entries/555");
            patch.Headers.ContentType.Should().Be("application/vnd.api+json");
            Body(3).ToString(Newtonsoft.Json.Formatting.None).Should().Be(@"{""data"":{""id"":""555"",""type"":""libraryEntries"",""attributes"":{""progress"":3,""status"":""current""}}}");
        }

        [Test]
        public void should_send_completed_at_episode_count()
        {
            Subject.UpdateProgress(_series, 12, true);

            Body(3)["data"]["attributes"].ToString(Newtonsoft.Json.Formatting.None).Should().Be(@"{""progress"":12,""status"":""completed""}");
        }

        [Test]
        public void should_not_lower_remote_progress()
        {
            _entries = @"[{""id"":""555"",""attributes"":{""progress"":5,""status"":""current""}}]";

            Subject.UpdateProgress(_series, 3, false);

            _requests.Should().HaveCount(3);
        }

        [Test]
        public void should_add_the_entry_when_the_library_has_none()
        {
            _entries = "[]";

            Subject.UpdateProgress(_series, 1, false);

            var create = _requests[3];
            create.Method.Should().Be(HttpMethod.Post);
            create.Url.ToString().Should().EndWith("/edge/library-entries");
            Body(3).ToString(Newtonsoft.Json.Formatting.None).Should().Be(@"{""data"":{""type"":""libraryEntries"",""attributes"":{""progress"":1,""status"":""current""},""relationships"":{""user"":{""data"":{""type"":""users"",""id"":""99""}},""anime"":{""data"":{""type"":""anime"",""id"":""5487""}}}}}");
        }

        [Test]
        public void should_skip_entries_without_a_kitsu_id()
        {
            Mocker.GetMock<IAnimeMappingService>().Setup(m => m.FindByAniDbId(10)).Returns((AnimeIdMapping)null);

            Subject.UpdateProgress(_series, 3, false);

            _requests.Should().BeEmpty();
        }
    }
}
