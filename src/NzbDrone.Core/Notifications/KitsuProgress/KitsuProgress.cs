using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using FluentValidation.Results;
using Newtonsoft.Json.Linq;
using NLog;
using NzbDrone.Common.Http;
using NzbDrone.Common.Serializer;
using NzbDrone.Core.Localization;
using NzbDrone.Core.MetadataSource.Mappings;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.Notifications.KitsuProgress
{
    // Writes watch progress to the Kitsu library of the user, signing in with the OAuth password grant. Entries that are not on the library yet are added.
    public class KitsuProgress : NotificationBase<KitsuProgressSettings>, IProgressTarget
    {
        private const string BaseUrl = "https://kitsu.io/api";
        private const string JsonApi = "application/vnd.api+json";

        private readonly IHttpClient _httpClient;
        private readonly IAnimeMappingService _mappings;
        private readonly ILocalizationService _localizationService;
        private readonly Logger _logger;

        private string _token;
        private string _userId;

        public KitsuProgress(IHttpClient httpClient, IAnimeMappingService mappings, ILocalizationService localizationService, Logger logger)
        {
            _httpClient = httpClient;
            _mappings = mappings;
            _localizationService = localizationService;
            _logger = logger;
        }

        public override string Name => "Kitsu Progress";
        public override string Link => "https://kitsu.io/";

        public void UpdateProgress(Series entry, int watchedEpisodeNumber, bool completed)
        {
            var kitsuId = _mappings.FindByAniDbId(entry.AniDbId)?.KitsuId ?? 0;

            if (kitsuId == 0)
            {
                _logger.Debug("{0} has no Kitsu id, not writing progress", entry.Title);

                return;
            }

            SignIn();

            var libraryEntry = (JObject.Parse(Send(HttpMethod.Get, $"/edge/library-entries?filter[user_id]={_userId}&filter[animeId]={kitsuId}").Content)["data"] as JArray)?.FirstOrDefault() as JObject;
            var attributes = libraryEntry?["attributes"];

            var decision = ProgressRule.Decide(entry, watchedEpisodeNumber, completed, attributes?.Value<int?>("progress") ?? 0, attributes?.Value<string>("status") == "completed");

            if (decision is not { } write)
            {
                return;
            }

            var status = write.Completed ? "completed" : "current";

            if (libraryEntry != null)
            {
                Send(HttpMethod.Patch, $"/edge/library-entries/{libraryEntry.Value<string>("id")}", new
                {
                    data = new { id = libraryEntry.Value<string>("id"), type = "libraryEntries", attributes = new { progress = write.Progress, status } }
                });

                return;
            }

            Send(HttpMethod.Post, "/edge/library-entries", new
            {
                data = new
                {
                    type = "libraryEntries",
                    attributes = new { progress = write.Progress, status },
                    relationships = new
                    {
                        user = new { data = new { type = "users", id = _userId } },
                        anime = new { data = new { type = "anime", id = kitsuId.ToString() } }
                    }
                }
            });
        }

        public override ValidationResult Test()
        {
            var failures = new List<ValidationFailure>();

            try
            {
                SignIn();
            }
            catch (HttpException ex) when (ex.Response.StatusCode == HttpStatusCode.BadRequest || ex.Response.StatusCode == HttpStatusCode.Unauthorized)
            {
                _logger.Error(ex, "Kitsu sign in failed: " + ex.Message);

                failures.Add(new ValidationFailure("Password", _localizationService.GetLocalizedString("NotificationsKitsuProgressSignInFailed")));
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "Unable to send test message: " + ex.Message);

                failures.Add(new ValidationFailure(string.Empty, _localizationService.GetLocalizedString("NotificationsValidationUnableToSendTestMessage", new Dictionary<string, object> { { "exceptionMessage", ex.Message } })));
            }

            return new ValidationResult(failures);
        }

        // Once per instance: the notification factory builds a new one for every poll, so a poll signs in once.
        private void SignIn()
        {
            if (_token != null)
            {
                return;
            }

            var request = new HttpRequest($"{BaseUrl}/oauth/token") { Method = HttpMethod.Post, RateLimit = TimeSpan.FromSeconds(1), RateLimitKey = "kitsu" };

            request.Headers.ContentType = "application/x-www-form-urlencoded";
            request.SetContent($"grant_type=password&username={Uri.EscapeDataString(Settings.Username)}&password={Uri.EscapeDataString(Settings.Password)}");

            _token = JObject.Parse(_httpClient.Execute(request).Content).Value<string>("access_token");
            _userId = (JObject.Parse(Send(HttpMethod.Get, "/edge/users?filter[self]=true").Content)["data"] as JArray)?[0].Value<string>("id");
        }

        private HttpResponse Send(HttpMethod method, string resource, object body = null)
        {
            var request = new HttpRequest(BaseUrl + resource) { Method = method, RateLimit = TimeSpan.FromSeconds(1), RateLimitKey = "kitsu" };

            request.Headers.Accept = JsonApi;
            request.Headers.Add("Authorization", $"Bearer {_token}");

            if (body != null)
            {
                request.Headers.ContentType = JsonApi;
                request.SetContent(body.ToJson());
            }

            return _httpClient.Execute(request);
        }
    }
}
