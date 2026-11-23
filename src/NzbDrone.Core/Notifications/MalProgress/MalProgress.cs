using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using FluentValidation;
using FluentValidation.Results;
using Newtonsoft.Json.Linq;
using NLog;
using NzbDrone.Common.Extensions;
using NzbDrone.Common.Http;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.Localization;
using NzbDrone.Core.MetadataSource.Mappings;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.Notifications.MalProgress
{
    // Writes watch progress to MyAnimeList. OAuth2 with PKCE against MAL directly: the user registers the MAL app (MalClientId) with {Kawarr URL}/oauth.html as redirect.
    public class MalProgress : NotificationBase<MalProgressSettings>, IProgressTarget
    {
        private const string ApiUrl = "https://api.myanimelist.net/v2";
        private const string AuthorizeUrl = "https://myanimelist.net/v1/oauth2/authorize";
        private const string TokenUrl = "https://myanimelist.net/v1/oauth2/token";

        private readonly IHttpClient _httpClient;
        private readonly IConfigService _configService;
        private readonly IAnimeMappingService _mappings;
        private readonly INotificationRepository _notificationRepository;
        private readonly ILocalizationService _localizationService;
        private readonly Logger _logger;

        public MalProgress(IHttpClient httpClient, IConfigService configService, IAnimeMappingService mappings, INotificationRepository notificationRepository, ILocalizationService localizationService, Logger logger)
        {
            _httpClient = httpClient;
            _configService = configService;
            _mappings = mappings;
            _notificationRepository = notificationRepository;
            _localizationService = localizationService;
            _logger = logger;
        }

        public override string Name => "MyAnimeList Progress";
        public override string Link => "https://myanimelist.net/";

        public void UpdateProgress(Series entry, int watchedEpisodeNumber, bool completed)
        {
            var malId = entry.MalIds?.FirstOrDefault() ?? 0;

            if (malId == 0)
            {
                malId = _mappings.FindByAniDbId(entry.AniDbId)?.MalId ?? 0;
            }

            if (malId == 0)
            {
                _logger.Debug("{0} has no MyAnimeList id, not writing progress", entry.Title);

                return;
            }

            RefreshTokenIfNecessary();

            JObject current;

            try
            {
                current = JObject.Parse(Send(HttpMethod.Get, $"/anime/{malId}?fields=my_list_status").Content)["my_list_status"] as JObject;
            }
            catch (HttpException ex) when (ex.Response.StatusCode == HttpStatusCode.NotFound)
            {
                _logger.Debug("MyAnimeList does not know anime {0} ({1})", malId, entry.Title);

                return;
            }

            var decision = ProgressRule.Decide(entry, watchedEpisodeNumber, completed, current?.Value<int?>("num_episodes_watched") ?? 0, current?.Value<string>("status") == "completed");

            if (decision is not { } write)
            {
                return;
            }

            Send(HttpMethod.Patch, $"/anime/{malId}/my_list_status", Form(("num_watched_episodes", write.Progress.ToString()), ("status", write.Completed ? "completed" : "watching")));
        }

        public override ValidationResult Test()
        {
            var failures = new List<ValidationFailure>();

            try
            {
                RefreshTokenIfNecessary();
                Send(HttpMethod.Get, "/users/@me");
            }
            catch (HttpException ex) when (ex.Response.StatusCode == HttpStatusCode.Unauthorized)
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

        public override object RequestAction(string action, IDictionary<string, string> query)
        {
            var clientId = _configService.MalClientId;

            if (action == "startOAuth")
            {
                if (clientId.IsNullOrWhiteSpace())
                {
                    throw new ValidationException(new[] { new ValidationFailure("SignIn", _localizationService.GetLocalizedString("ImportListsMyAnimeListSettingsClientIdMissing")) });
                }

                // MAL only supports the "plain" PKCE method: the challenge is the verifier itself (43-128 unreserved characters).
                var verifier = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48)).Replace('+', '-').Replace('/', '_');
                var redirectUri = query["callbackUrl"];

                return new
                {
                    OauthUrl = $"{AuthorizeUrl}?response_type=code&client_id={Uri.EscapeDataString(clientId)}&code_challenge={verifier}&code_challenge_method=plain&redirect_uri={Uri.EscapeDataString(redirectUri)}",
                    CodeVerifier = verifier,
                    RedirectUri = redirectUri
                };
            }

            if (action == "getOAuthToken")
            {
                var token = RequestToken(Form(("client_id", clientId), ("grant_type", "authorization_code"), ("code", query["code"]), ("redirect_uri", query["redirectUri"]), ("code_verifier", query["codeVerifier"])));

                return new
                {
                    accessToken = token.Value<string>("access_token"),
                    refreshToken = token.Value<string>("refresh_token"),
                    expires = DateTime.UtcNow.AddSeconds(token.Value<int>("expires_in"))
                };
            }

            return new { };
        }

        private static string Form(params (string Key, string Value)[] fields)
        {
            return string.Join("&", fields.Select(f => $"{Uri.EscapeDataString(f.Key)}={Uri.EscapeDataString(f.Value ?? string.Empty)}"));
        }

        private void RefreshTokenIfNecessary()
        {
            if (Settings.Expires >= DateTime.UtcNow.AddMinutes(5))
            {
                return;
            }

            _logger.Trace("Refreshing MyAnimeList token");

            var token = RequestToken(Form(("client_id", _configService.MalClientId), ("grant_type", "refresh_token"), ("refresh_token", Settings.RefreshToken)));

            Settings.AccessToken = token.Value<string>("access_token");
            Settings.RefreshToken = token.Value<string>("refresh_token") ?? Settings.RefreshToken;
            Settings.Expires = DateTime.UtcNow.AddSeconds(token.Value<int>("expires_in"));

            if (Definition.Id > 0)
            {
                _notificationRepository.UpdateSettings((NotificationDefinition)Definition);
            }
        }

        private JObject RequestToken(string form)
        {
            var request = new HttpRequest(TokenUrl) { Method = HttpMethod.Post, RateLimit = TimeSpan.FromSeconds(1), RateLimitKey = "mal" };

            request.Headers.ContentType = "application/x-www-form-urlencoded";
            request.SetContent(form);

            return JObject.Parse(_httpClient.Execute(request).Content);
        }

        private HttpResponse Send(HttpMethod method, string resource, string form = null)
        {
            var request = new HttpRequest(ApiUrl + resource) { Method = method, RateLimit = TimeSpan.FromSeconds(1), RateLimitKey = "mal" };

            request.Headers.Add("Authorization", $"Bearer {Settings.AccessToken}");

            if (form != null)
            {
                request.Headers.ContentType = "application/x-www-form-urlencoded";
                request.SetContent(form);
            }

            return _httpClient.Execute(request);
        }
    }
}
