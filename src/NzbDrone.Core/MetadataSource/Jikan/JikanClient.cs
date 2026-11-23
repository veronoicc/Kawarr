using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;
using NzbDrone.Common.EnvironmentInfo;
using NzbDrone.Common.Http;
using NzbDrone.Common.Serializer;

namespace NzbDrone.Core.MetadataSource.Jikan
{
    public interface IJikanClient
    {
        JikanEpisodePage GetEpisodes(int malId, int page);
    }

    public class JikanClient : IJikanClient
    {
        private const string Endpoint = "https://api.jikan.moe/v4";

        private static readonly JsonSerializerOptions SerializerOptions = STJson.GetSerializerSettings();

        private readonly IHttpClient _httpClient;

        public JikanClient(IHttpClient httpClient)
        {
            _httpClient = httpClient;
        }

        public JikanEpisodePage GetEpisodes(int malId, int page)
        {
            var path = string.Format(CultureInfo.InvariantCulture, "/anime/{0}/episodes?page={1}", malId, page);

            var request = new HttpRequest(Endpoint + path)
            {
                RateLimit = TimeSpan.FromMilliseconds(1000),
                RateLimitKey = "jikan",
                SuppressHttpError = true,
                LogResponseContent = false
            };

            request.Headers["Accept"] = "application/json";
            request.Headers["User-Agent"] = $"Kawarr/{BuildInfo.Version}";

            HttpResponse response;

            try
            {
                response = _httpClient.Execute(request);
            }
            catch (Exception ex) when (ex is WebException || ex is HttpRequestException || ex is HttpException || ex is TimeoutException)
            {
                throw new JikanException($"Jikan request for {path} failed ({ex.GetType().Name})");
            }

            if (response.HasHttpError)
            {
                throw new JikanException($"Jikan returned HTTP {(int)response.StatusCode} for {path}");
            }

            try
            {
                var result = JsonSerializer.Deserialize<JikanEpisodePage>(response.ResponseData, SerializerOptions);

                return result?.Data == null
                    ? throw new JikanException($"Jikan returned no episode data for {path}")
                    : result;
            }
            catch (JsonException)
            {
                throw new JikanException($"Jikan returned an unreadable response for {path}");
            }
        }
    }

    public class JikanException : Exception
    {
        public JikanException(string message)
            : base(message)
        {
        }
    }

    public class JikanEpisodePage
    {
        public JikanPagination Pagination { get; set; }
        public List<JikanEpisode> Data { get; set; } = new List<JikanEpisode>();
    }

    public class JikanPagination
    {
        [JsonPropertyName("has_next_page")]
        public bool HasNextPage { get; set; }
    }

    public class JikanEpisode
    {
        // The episode number.
        [JsonPropertyName("mal_id")]
        public int MalId { get; set; }

        // Null when Jikan omits the field; callers must not treat that as false.
        public bool? Filler { get; set; }
        public bool? Recap { get; set; }
    }
}
