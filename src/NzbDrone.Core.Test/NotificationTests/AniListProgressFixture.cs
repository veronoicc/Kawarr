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
using NzbDrone.Core.Configuration;
using NzbDrone.Core.MetadataSource.Mappings;
using NzbDrone.Core.Notifications;
using NzbDrone.Core.Notifications.AniListProgress;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Core.Tv;
using AniListProgressNotification = NzbDrone.Core.Notifications.AniListProgress.AniListProgress;

namespace NzbDrone.Core.Test.NotificationTests
{
    [TestFixture]
    public class AniListProgressFixture : CoreTest<AniListProgressNotification>
    {
        private readonly List<HttpRequest> _requests = new();
        private string _entry;
        private Series _series;

        [SetUp]
        public void Setup()
        {
            _requests.Clear();
            _entry = @"{""progress"":2,""status"":""CURRENT""}";
            _series = new Series { AniDbId = 10, Title = "Frieren", EpisodeCount = 12, AniListIds = new HashSet<int> { 154587 } };

            Subject.Definition = new NotificationDefinition { Settings = new AniListProgressSettings { AccessToken = "tok" } };
            Mocker.GetMock<IConfigService>().SetupGet(c => c.AniListClientId).Returns("1234");

            Mocker.GetMock<IHttpClient>()
                  .Setup(c => c.Execute(It.IsAny<HttpRequest>()))
                  .Returns<HttpRequest>(r =>
                  {
                      _requests.Add(r);

                      var body = r.ContentData == null ? string.Empty : Encoding.UTF8.GetString(r.ContentData);
                      var content = body.Contains("SaveMediaListEntry") ? @"{""data"":{""SaveMediaListEntry"":{""id"":1}}}" : $@"{{""data"":{{""Media"":{{""mediaListEntry"":{_entry}}}}}}}";

                      return new HttpResponse(r, new HttpHeader(), content, HttpStatusCode.OK);
                  });
        }

        private JObject Body(int index) => JObject.Parse(Encoding.UTF8.GetString(_requests[index].ContentData));

        [Test]
        public void should_save_media_list_entry_with_progress_and_current_status()
        {
            Subject.UpdateProgress(_series, 3, false);

            _requests.Should().HaveCount(2);

            var save = _requests[1];
            save.Url.Host.Should().Be("graphql.anilist.co");
            save.Method.Should().Be(HttpMethod.Post);
            save.Headers["Authorization"].Should().Be("Bearer tok");
            save.RateLimit.Should().Be(TimeSpan.FromMilliseconds(2000));
            save.RateLimitKey.Should().Be("anilist");

            Body(1).Value<string>("query").Should().Contain("SaveMediaListEntry(mediaId: $id, progress: $p, status: $s)");
            Body(1)["variables"].ToString(Newtonsoft.Json.Formatting.None).Should().Be(@"{""id"":154587,""p"":3,""s"":""CURRENT""}");
        }

        [Test]
        public void should_save_completed_status_at_episode_count()
        {
            Subject.UpdateProgress(_series, 12, true);

            Body(1)["variables"].Value<string>("s").Should().Be("COMPLETED");
            Body(1)["variables"].Value<int>("p").Should().Be(12);
        }

        [Test]
        public void should_not_lower_remote_progress()
        {
            _entry = @"{""progress"":5,""status"":""CURRENT""}";

            Subject.UpdateProgress(_series, 3, false);

            _requests.Should().HaveCount(1);
        }

        [Test]
        public void should_create_the_entry_when_the_list_has_none()
        {
            _entry = "null";

            Subject.UpdateProgress(_series, 1, false);

            Body(1)["variables"].Value<int>("p").Should().Be(1);
        }

        [Test]
        public void should_find_the_media_id_through_the_mapping()
        {
            _series.AniListIds.Clear();
            Mocker.GetMock<IAnimeMappingService>().Setup(m => m.FindByAniDbId(10)).Returns(new AnimeIdMapping { AniDbId = 10, AniListId = 777 });

            Subject.UpdateProgress(_series, 3, false);

            Body(1)["variables"].Value<int>("id").Should().Be(777);
        }

        [Test]
        public void should_do_nothing_without_a_client_id()
        {
            Mocker.GetMock<IConfigService>().SetupGet(c => c.AniListClientId).Returns(string.Empty);

            Subject.UpdateProgress(_series, 3, false);

            _requests.Should().BeEmpty();
        }
    }
}
