using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using NLog;
using NzbDrone.Common.EnvironmentInfo;
using NzbDrone.Common.Http;
using NzbDrone.Common.Serializer;

namespace NzbDrone.Core.MetadataSource.AniList
{
    public interface IAniListClient
    {
        AniListMedia GetMedia(int aniListId);
        List<AniListMedia> GetMediaBatch(IEnumerable<int> ids);
        List<AniListMedia> GetSeason(string season, int year);
    }

    public class AniListClient : IAniListClient
    {
        private const string Endpoint = "https://graphql.anilist.co";
        private const int BatchSize = 50;

        private const string MediaFields = "id idMal title{romaji english native} synonyms format status season seasonYear startDate{year month day} episodes duration source isAdult studios{edges{isMain node{name}}} coverImage{extraLarge large} bannerImage nextAiringEpisode{airingAt episode} airingSchedule(perPage:50){nodes{airingAt episode}}";

        private const string SeasonFields = "id idMal title{romaji english native} format episodes studios(isMain:true){nodes{name}} startDate{year month day} nextAiringEpisode{airingAt episode} coverImage{large} genres";

        private const string MediaQuery = "query($id:Int){Media(id:$id,type:ANIME){" + MediaFields + "}}";

        private const string BatchQuery = "query($ids:[Int],$page:Int,$perPage:Int){Page(page:$page,perPage:$perPage){pageInfo{hasNextPage} media(id_in:$ids,type:ANIME){" + MediaFields + "}}}";

        private const string SeasonQuery = "query($season:MediaSeason,$year:Int,$page:Int){Page(page:$page,perPage:50){pageInfo{hasNextPage} media(season:$season,seasonYear:$year,type:ANIME,format_in:[TV,TV_SHORT,ONA,OVA,MOVIE,SPECIAL],sort:POPULARITY_DESC){" + SeasonFields + "}}}";

        private static readonly JsonSerializerOptions SerializerOptions = STJson.GetSerializerSettings();

        private readonly IHttpClient _httpClient;
        private readonly Logger _logger;

        public AniListClient(IHttpClient httpClient, Logger logger)
        {
            _httpClient = httpClient;
            _logger = logger;
        }

        public AniListMedia GetMedia(int aniListId)
        {
            return Query(MediaQuery, new { id = aniListId }, data => Deserialize<AniListMedia>(data, "Media"));
        }

        public List<AniListMedia> GetMediaBatch(IEnumerable<int> ids)
        {
            var result = new List<AniListMedia>();

            foreach (var chunk in ids.Distinct().Chunk(BatchSize))
            {
                result.AddRange(Query(BatchQuery, new { ids = chunk, page = 1, perPage = BatchSize }, data => DeserializePage(data).Media));
            }

            return result;
        }

        public List<AniListMedia> GetSeason(string season, int year)
        {
            var result = new List<AniListMedia>();
            var page = 1;
            bool hasNext;

            do
            {
                var current = Query(SeasonQuery, new { season, year, page }, DeserializePage);

                result.AddRange(current.Media);
                hasNext = current.PageInfo?.HasNextPage ?? false;
                page++;
            }
            while (hasNext);

            return result;
        }

        private T Query<T>(string query, object variables, Func<JsonElement, T> extract)
        {
            var response = Post(query, variables);

            if (response.StatusCode == (HttpStatusCode)429)
            {
                var wait = int.TryParse(response.Headers["Retry-After"], NumberStyles.Integer, CultureInfo.InvariantCulture, out var seconds) ? seconds : 60;

                _logger.Warn("AniList rate limit hit, retrying in {0}s", wait);
                Thread.Sleep(TimeSpan.FromSeconds(wait));

                response = Post(query, variables);

                if (response.StatusCode == (HttpStatusCode)429)
                {
                    throw new AniListException("AniList rate limit exceeded");
                }
            }

            using var document = ParseBody(response);
            var root = document.RootElement;

            if (root.TryGetProperty("errors", out var errors) && errors.ValueKind == JsonValueKind.Array && errors.GetArrayLength() > 0)
            {
                var messages = errors.EnumerateArray().Select(e => e.TryGetProperty("message", out var m) ? m.GetString() : "unknown error");

                throw new AniListException($"AniList error: {string.Join("; ", messages)}");
            }

            if (!response.HasHttpError && root.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Object)
            {
                return extract(data);
            }

            throw new AniListException($"AniList returned HTTP {(int)response.StatusCode}");
        }

        private HttpResponse Post(string query, object variables)
        {
            var request = new HttpRequest(Endpoint)
            {
                Method = HttpMethod.Post,
                RateLimit = TimeSpan.FromMilliseconds(2000),
                RateLimitKey = "anilist",
                SuppressHttpError = true,
                LogResponseContent = false
            };

            request.Headers["Content-Type"] = "application/json";
            request.Headers["Accept"] = "application/json";
            request.Headers["User-Agent"] = $"Kawarr/{BuildInfo.Version}";
            request.SetContent(JsonSerializer.Serialize(new { query, variables }));

            return _httpClient.Execute(request);
        }

        private static JsonDocument ParseBody(HttpResponse response)
        {
            try
            {
                return JsonDocument.Parse(response.ResponseData);
            }
            catch (JsonException)
            {
                throw new AniListException($"AniList returned an unreadable response (HTTP {(int)response.StatusCode})");
            }
        }

        private static T Deserialize<T>(JsonElement data, string property)
        {
            return data.TryGetProperty(property, out var element) && element.ValueKind == JsonValueKind.Object
                ? element.Deserialize<T>(SerializerOptions)
                : default;
        }

        private static AniListPage DeserializePage(JsonElement data)
        {
            return Deserialize<AniListPage>(data, "Page") ?? new AniListPage();
        }

        private class AniListPage
        {
            public AniListPageInfo PageInfo { get; set; }
            public List<AniListMedia> Media { get; set; } = new List<AniListMedia>();
        }

        private class AniListPageInfo
        {
            public bool HasNextPage { get; set; }
        }
    }
}
