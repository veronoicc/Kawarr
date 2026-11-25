using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text.Json.Nodes;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Http;
using NzbDrone.Core.MetadataSource.AniList;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.MetadataSource.AniList
{
    [TestFixture]
    public class AniListClientFixture : CoreTest<AniListClient>
    {
        private readonly List<HttpRequest> _requests = new List<HttpRequest>();
        private readonly Queue<HttpResponse> _responses = new Queue<HttpResponse>();

        [SetUp]
        public void Setup()
        {
            _requests.Clear();
            _responses.Clear();

            Mocker.GetMock<IHttpClient>()
                  .Setup(c => c.Execute(It.IsAny<HttpRequest>()))
                  .Returns<HttpRequest>(r =>
                  {
                      _requests.Add(r);
                      var next = _responses.Dequeue();
                      return new HttpResponse(r, next.Headers, next.ResponseData, next.StatusCode);
                  });
        }

        private void GivenResponse(string body, HttpStatusCode status = HttpStatusCode.OK, string retryAfter = null)
        {
            var headers = new HttpHeader();

            if (retryAfter != null)
            {
                headers["Retry-After"] = retryAfter;
            }

            _responses.Enqueue(new HttpResponse(new HttpRequest("https://graphql.anilist.co"), headers, body, status));
        }

        private static string MediaJson(int id)
        {
            return JsonNode.Parse(ReadAllTextStatic($"Files/AniList/media-{id}.json"))["data"]["Media"].ToJsonString();
        }

        private static string ReadAllTextStatic(string path)
        {
            return System.IO.File.ReadAllText(System.IO.Path.Combine(AppContext.BaseDirectory, path));
        }

        private static string PageJson(bool hasNext, params int[] ids)
        {
            return "{\"data\":{\"Page\":{\"pageInfo\":{\"hasNextPage\":" + (hasNext ? "true" : "false") + "},\"media\":[" + string.Join(",", ids.Select(MediaJson)) + "]}}}";
        }

        [Test]
        public void should_parse_media_fixture()
        {
            GivenResponse(ReadAllText("Files/AniList/media-16498.json"));

            var media = Subject.GetMedia(16498);

            media.Id.Should().Be(16498);
            media.IdMal.Should().Be(16498);
            media.Title.Romaji.Should().Be("Shingeki no Kyojin");
            media.Title.English.Should().Be("Attack on Titan");
            media.Title.Native.Should().Be("進撃の巨人");
            media.Format.Should().Be("TV");
            media.Season.Should().Be("SPRING");
            media.SeasonYear.Should().Be(2013);
            media.StartDate.Year.Should().Be(2013);
            media.StartDate.Month.Should().Be(4);
            media.StartDate.Day.Should().Be(7);
            media.Episodes.Should().Be(25);
            media.Duration.Should().Be(24);
            media.Source.Should().Be("MANGA");
            media.IsAdult.Should().BeFalse();
            media.Synonyms.Should().Contain("SnK");
            media.Studios.Edges.Should().Contain(e => e.IsMain);
            media.CoverImage.ExtraLarge.Should().StartWith("https://");
            media.AiringSchedule.Nodes.Should().BeEmpty();
        }

        [Test]
        public void should_parse_airing_data_from_airing_series_fixture()
        {
            GivenResponse(ReadAllText("Files/AniList/media-154587.json"));

            var media = Subject.GetMedia(154587);

            media.Title.English.Should().StartWith("Frieren: Beyond Journey");
            media.AiringSchedule.Nodes.Should().NotBeEmpty();
            media.AiringSchedule.Nodes.Should().OnlyContain(n => n.AiringAt > 0 && n.Episode > 0);
        }

        [Test]
        public void should_post_graphql_with_rate_limit()
        {
            GivenResponse(ReadAllText("Files/AniList/media-16498.json"));

            Subject.GetMedia(16498);

            var request = _requests.Single();
            request.Method.Should().Be(System.Net.Http.HttpMethod.Post);
            request.Url.FullUri.TrimEnd('/').Should().Be("https://graphql.anilist.co");
            request.RateLimit.Should().Be(TimeSpan.FromMilliseconds(2000));
            request.RateLimitKey.Should().Be("anilist");

            var body = JsonNode.Parse(System.Text.Encoding.UTF8.GetString(request.ContentData));
            body["query"].ToString().Should().Contain("Media(id:$id");
            body["query"].ToString().Should().Contain("airingSchedule");
            ((int)body["variables"]["id"]).Should().Be(16498);
        }

        [Test]
        public void should_retry_once_after_429_honouring_retry_after()
        {
            GivenResponse("{}", (HttpStatusCode)429, "0");
            GivenResponse(ReadAllText("Files/AniList/media-16498.json"));

            Subject.GetMedia(16498).Id.Should().Be(16498);

            _requests.Should().HaveCount(2);
            ExceptionVerification.ExpectedWarns(1);
        }

        [Test]
        public void should_throw_after_second_429()
        {
            GivenResponse("{}", (HttpStatusCode)429, "0");
            GivenResponse("{}", (HttpStatusCode)429, "0");

            Action act = () => Subject.GetMedia(16498);

            act.Should().Throw<AniListException>();
            _requests.Should().HaveCount(2);
            ExceptionVerification.ExpectedWarns(1);
        }

        [Test]
        public void should_throw_on_graphql_errors()
        {
            GivenResponse("{\"errors\":[{\"message\":\"Not Found.\",\"status\":404}],\"data\":{\"Media\":null}}", HttpStatusCode.NotFound);

            Action act = () => Subject.GetMedia(1);

            act.Should().Throw<AniListException>().WithMessage("*Not Found*");
        }

        [Test]
        public void should_batch_ids_in_chunks_of_50()
        {
            GivenResponse(PageJson(false, 16498, 20958));
            GivenResponse(PageJson(false, 21507));

            var ids = Enumerable.Range(1, 60).ToList();
            ids[0] = 16498;

            var media = Subject.GetMediaBatch(ids);

            _requests.Should().HaveCount(2);
            media.Select(m => m.Id).Should().Equal(16498, 20958, 21507);

            var firstBody = JsonNode.Parse(System.Text.Encoding.UTF8.GetString(_requests[0].ContentData));
            firstBody["variables"]["ids"].AsArray().Should().HaveCount(50);
        }

        [Test]
        public void should_return_empty_batch_without_request()
        {
            Subject.GetMediaBatch(Array.Empty<int>()).Should().BeEmpty();

            _requests.Should().BeEmpty();
        }

        [Test]
        public void should_page_through_season()
        {
            GivenResponse(PageJson(true, 16498));
            GivenResponse(PageJson(false, 20958));

            var media = Subject.GetSeason("SPRING", 2013);

            media.Select(m => m.Id).Should().Equal(16498, 20958);
            _requests.Should().HaveCount(2);

            var body = JsonNode.Parse(System.Text.Encoding.UTF8.GetString(_requests[1].ContentData));
            ((int)body["variables"]["page"]).Should().Be(2);
            body["variables"]["season"].ToString().Should().Be("SPRING");
            ((int)body["variables"]["year"]).Should().Be(2013);
            body["query"].ToString().Should().Contain("format_in:[TV,TV_SHORT,ONA,OVA,MOVIE,SPECIAL]");
            body["query"].ToString().Should().Contain("sort:POPULARITY_DESC");
        }
    }
}
