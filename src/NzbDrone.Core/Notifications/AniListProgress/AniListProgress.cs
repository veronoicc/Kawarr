using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using FluentValidation.Results;
using Newtonsoft.Json.Linq;
using NLog;
using NzbDrone.Common.Extensions;
using NzbDrone.Common.Http;
using NzbDrone.Common.Serializer;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.Localization;
using NzbDrone.Core.MetadataSource.Mappings;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.Notifications.AniListProgress
{
    // Writes watch progress to the AniList anime list of the user the PIN-flow token belongs to.
    public class AniListProgress : NotificationBase<AniListProgressSettings>, IProgressTarget
    {
        private const string ApiUrl = "https://graphql.anilist.co";

        private const string EntryQuery = "query ($id: Int) { Media(id: $id, type: ANIME) { mediaListEntry { progress status } } }";
        private const string SaveMutation = "mutation ($id: Int, $p: Int, $s: MediaListStatus) { SaveMediaListEntry(mediaId: $id, progress: $p, status: $s) { id progress status } }";
        private const string ViewerQuery = "query { Viewer { id } }";

        private readonly IHttpClient _httpClient;
        private readonly IConfigService _configService;
        private readonly IAnimeMappingService _mappings;
        private readonly ILocalizationService _localizationService;
        private readonly Logger _logger;

        public AniListProgress(IHttpClient httpClient, IConfigService configService, IAnimeMappingService mappings, ILocalizationService localizationService, Logger logger)
        {
            _httpClient = httpClient;
            _configService = configService;
            _mappings = mappings;
            _localizationService = localizationService;
            _logger = logger;
        }

        public override string Name => "AniList Progress";
        public override string Link => "https://anilist.co/";

        public void UpdateProgress(Series entry, int watchedEpisodeNumber, bool completed)
        {
            // The client id builds the authorize link of the PIN flow; without it write-back is off (see the health check).
            if (_configService.AniListClientId.IsNullOrWhiteSpace())
            {
                return;
            }

            var mediaId = entry.AniListIds?.FirstOrDefault() ?? 0;

            if (mediaId == 0)
            {
                mediaId = _mappings.FindByAniDbId(entry.AniDbId)?.AniListId ?? 0;
            }

            if (mediaId == 0)
            {
                _logger.Debug("{0} has no AniList id, not writing progress", entry.Title);

                return;
            }

            JObject current;

            try
            {
                current = Send(EntryQuery, new { id = mediaId }).SelectToken("data.Media.mediaListEntry") as JObject;
            }
            catch (HttpException ex) when (ex.Response.StatusCode == HttpStatusCode.NotFound)
            {
                _logger.Debug("AniList does not know media {0} ({1})", mediaId, entry.Title);

                return;
            }

            var decision = ProgressRule.Decide(entry, watchedEpisodeNumber, completed, current?.Value<int?>("progress") ?? 0, current?.Value<string>("status") == "COMPLETED");

            if (decision is not { } write)
            {
                return;
            }

            Send(SaveMutation, new { id = mediaId, p = write.Progress, s = write.Completed ? "COMPLETED" : "CURRENT" });
        }

        public override ValidationResult Test()
        {
            var failures = new List<ValidationFailure>();

            if (_configService.AniListClientId.IsNullOrWhiteSpace())
            {
                failures.Add(new ValidationFailure(string.Empty, _localizationService.GetLocalizedString("AniListProgressClientIdMissingHealthCheckMessage")));
            }

            try
            {
                Send(ViewerQuery, new { });
            }
            catch (HttpException ex) when (ex.Response.StatusCode == HttpStatusCode.Unauthorized || ex.Response.StatusCode == HttpStatusCode.BadRequest)
            {
                _logger.Error(ex, "Access Token is invalid: " + ex.Message);

                failures.Add(new ValidationFailure("AccessToken", _localizationService.GetLocalizedString("NotificationsValidationInvalidAccessToken")));
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "Unable to send test message: " + ex.Message);

                failures.Add(new ValidationFailure(string.Empty, _localizationService.GetLocalizedString("NotificationsValidationUnableToSendTestMessage", new Dictionary<string, object> { { "exceptionMessage", ex.Message } })));
            }

            return new ValidationResult(failures);
        }

        private JObject Send(string query, object variables)
        {
            var request = new HttpRequest(ApiUrl)
            {
                Method = HttpMethod.Post,

                // AniList allows ~30 requests/minute; every AniList call shares one budget.
                RateLimit = TimeSpan.FromMilliseconds(2000),
                RateLimitKey = "anilist"
            };

            request.Headers.ContentType = "application/json";
            request.Headers.Accept = "application/json";
            request.Headers.Add("Authorization", $"Bearer {Settings.AccessToken}");
            request.SetContent(new { query, variables }.ToJson());

            var body = JObject.Parse(_httpClient.Execute(request).Content);

            if (body["errors"] is JArray { Count: > 0 } errors)
            {
                throw new InvalidOperationException($"AniList: {errors[0].Value<string>("message")}");
            }

            return body;
        }
    }
}
