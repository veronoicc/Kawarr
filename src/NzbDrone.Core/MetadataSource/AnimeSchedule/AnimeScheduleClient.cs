using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using NzbDrone.Common.EnvironmentInfo;
using NzbDrone.Common.Http;
using NzbDrone.Common.Serializer;
using NzbDrone.Core.Configuration;

namespace NzbDrone.Core.MetadataSource.AnimeSchedule
{
    public interface IAnimeScheduleClient
    {
        // Route (slug) of the entry, or null when AnimeSchedule does not know the AniDB id.
        string FindRoute(int aniDbId);

        // type is "sub" or "dub"; the week is the ISO week.
        List<AnimeScheduleTimetableEntry> GetTimetable(string type, int year, int week);
    }

    public class AnimeScheduleClient : IAnimeScheduleClient
    {
        private const string Endpoint = "https://animeschedule.net/api/v3";

        private static readonly JsonSerializerOptions SerializerOptions = STJson.GetSerializerSettings();

        private readonly IHttpClient _httpClient;
        private readonly IConfigService _configService;

        public AnimeScheduleClient(IHttpClient httpClient, IConfigService configService)
        {
            _httpClient = httpClient;
            _configService = configService;
        }

        public string FindRoute(int aniDbId)
        {
            var result = Get<AnimeScheduleAnimeList>(string.Format(CultureInfo.InvariantCulture, "/anime?anidb-ids={0}", aniDbId));

            return result?.Anime?.FirstOrDefault(a => !string.IsNullOrWhiteSpace(a.Route))?.Route;
        }

        public List<AnimeScheduleTimetableEntry> GetTimetable(string type, int year, int week)
        {
            return Get<List<AnimeScheduleTimetableEntry>>(string.Format(CultureInfo.InvariantCulture, "/timetables/{0}?year={1}&week={2}&tz=UTC", type, year, week))
                   ?? new List<AnimeScheduleTimetableEntry>();
        }

        private T Get<T>(string path)
        {
            var token = _configService.AnimeScheduleToken?.Trim();

            if (string.IsNullOrEmpty(token))
            {
                throw new AnimeScheduleException("AnimeSchedule token is not configured");
            }

            var request = new HttpRequest(Endpoint + path)
            {
                RateLimit = TimeSpan.FromMilliseconds(600),
                RateLimitKey = "animeschedule",
                SuppressHttpError = true,
                LogResponseContent = false
            };

            request.Headers["Accept"] = "application/json";
            request.Headers["User-Agent"] = $"Kawarr/{BuildInfo.Version}";
            request.Headers["Authorization"] = $"Bearer {token}";

            HttpResponse response;

            try
            {
                response = _httpClient.Execute(request);
            }
            catch (Exception ex) when (ex is WebException || ex is HttpRequestException || ex is HttpException || ex is TimeoutException)
            {
                throw new AnimeScheduleException($"AnimeSchedule request for {path} failed ({ex.GetType().Name})");
            }

            if (response.HasHttpError)
            {
                throw new AnimeScheduleException($"AnimeSchedule returned HTTP {(int)response.StatusCode} for {path}");
            }

            try
            {
                return JsonSerializer.Deserialize<T>(response.ResponseData, SerializerOptions);
            }
            catch (JsonException)
            {
                throw new AnimeScheduleException($"AnimeSchedule returned an unreadable response for {path}");
            }
        }
    }

    public class AnimeScheduleException : Exception
    {
        public AnimeScheduleException(string message)
            : base(message)
        {
        }
    }

    public class AnimeScheduleAnimeList
    {
        public List<AnimeScheduleAnime> Anime { get; set; }
    }

    public class AnimeScheduleAnime
    {
        public string Route { get; set; }
        public string Title { get; set; }
    }

    public class AnimeScheduleTimetableEntry
    {
        public string Route { get; set; }
        public DateTime? EpisodeDate { get; set; }
        public int EpisodeNumber { get; set; }
        public DateTime? DelayedUntil { get; set; }
        public string AiringStatus { get; set; }
    }
}
