using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using NzbDrone.Common.EnvironmentInfo;
using NzbDrone.Common.Http;
using NzbDrone.Common.Serializer;
using NzbDrone.Core.Configuration;

namespace NzbDrone.Core.MetadataSource.Tmdb
{
    public interface ITmdbClient
    {
        TmdbSeason GetSeason(int tvId, int season);
        List<TmdbEpisodeGroupSummary> GetEpisodeGroups(int tvId);
        TmdbEpisodeGroup GetEpisodeGroup(string id);
    }

    public class TmdbClient : ITmdbClient
    {
        private const string Endpoint = "https://api.themoviedb.org/3";

        // A v3 api key is 32 hex characters, a v4 read access token is a much longer JWT.
        private const int ApiKeyLength = 40;

        private static readonly JsonSerializerOptions SerializerOptions = STJson.GetSerializerSettings();

        private readonly IHttpClient _httpClient;
        private readonly IConfigService _configService;

        public TmdbClient(IHttpClient httpClient, IConfigService configService)
        {
            _httpClient = httpClient;
            _configService = configService;
        }

        public TmdbSeason GetSeason(int tvId, int season)
        {
            return Get<TmdbSeason>(string.Format(CultureInfo.InvariantCulture, "/tv/{0}/season/{1}", tvId, season));
        }

        public List<TmdbEpisodeGroupSummary> GetEpisodeGroups(int tvId)
        {
            return Get<TmdbEpisodeGroupList>(string.Format(CultureInfo.InvariantCulture, "/tv/{0}/episode_groups", tvId)).Results ?? new List<TmdbEpisodeGroupSummary>();
        }

        public TmdbEpisodeGroup GetEpisodeGroup(string id)
        {
            return Get<TmdbEpisodeGroup>($"/tv/episode_group/{Uri.EscapeDataString(id)}");
        }

        private T Get<T>(string path)
        {
            var key = _configService.TmdbApiKey;

            if (string.IsNullOrWhiteSpace(key))
            {
                throw new TmdbNotConfiguredException();
            }

            key = key.Trim();

            var bearer = key.Length > ApiKeyLength;
            var url = new HttpUri(Endpoint + path);

            if (!bearer)
            {
                url = url.AddQueryParam("api_key", key);
            }

            var request = new HttpRequest(url.FullUri)
            {
                RateLimit = TimeSpan.FromMilliseconds(250),
                RateLimitKey = "tmdb",
                SuppressHttpError = true,
                LogResponseContent = false
            };

            request.Headers["Accept"] = "application/json";
            request.Headers["User-Agent"] = $"Kawarr/{BuildInfo.Version}";

            if (bearer)
            {
                request.Headers["Authorization"] = $"Bearer {key}";
            }

            HttpResponse response;

            try
            {
                response = _httpClient.Execute(request);
            }
            catch (Exception ex) when (ex is WebException || ex is HttpRequestException || ex is HttpException || ex is TimeoutException)
            {
                // The exception message carries the url, which holds the api key for v3 keys; keep it out of the error.
                throw new TmdbException($"TMDB request for {path} failed ({ex.GetType().Name})");
            }

            if (response.HasHttpError)
            {
                throw new TmdbException($"TMDB returned HTTP {(int)response.StatusCode} for {path}");
            }

            try
            {
                return JsonSerializer.Deserialize<T>(response.ResponseData, SerializerOptions);
            }
            catch (JsonException)
            {
                throw new TmdbException($"TMDB returned an unreadable response for {path}");
            }
        }
    }
}
