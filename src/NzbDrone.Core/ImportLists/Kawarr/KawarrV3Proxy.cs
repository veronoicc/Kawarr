using System;
using System.Collections.Generic;
using System.Net;
using FluentValidation.Results;
using Newtonsoft.Json;
using NLog;
using NzbDrone.Common.Extensions;
using NzbDrone.Common.Http;
using NzbDrone.Core.Localization;

namespace NzbDrone.Core.ImportLists.Kawarr
{
    public interface IKawarrV3Proxy
    {
        List<KawarrSeries> GetSeries(KawarrSettings settings);
        List<KawarrProfile> GetQualityProfiles(KawarrSettings settings);
        List<KawarrProfile> GetLanguageProfiles(KawarrSettings settings);
        List<KawarrRootFolder> GetRootFolders(KawarrSettings settings);
        List<KawarrTag> GetTags(KawarrSettings settings);
        ValidationFailure Test(KawarrSettings settings);
    }

    public class KawarrV3Proxy : IKawarrV3Proxy
    {
        private readonly IHttpClient _httpClient;
        private readonly Logger _logger;
        private readonly ILocalizationService _localizationService;

        public KawarrV3Proxy(IHttpClient httpClient, ILocalizationService localizationService, Logger logger)
        {
            _httpClient = httpClient;
            _localizationService = localizationService;
            _logger = logger;
        }

        public List<KawarrSeries> GetSeries(KawarrSettings settings)
        {
            return Execute<KawarrSeries>("/api/v3/series", settings);
        }

        public List<KawarrProfile> GetQualityProfiles(KawarrSettings settings)
        {
            return Execute<KawarrProfile>("/api/v3/qualityprofile", settings);
        }

        public List<KawarrProfile> GetLanguageProfiles(KawarrSettings settings)
        {
            return Execute<KawarrProfile>("/api/v3/languageprofile", settings);
        }

        public List<KawarrRootFolder> GetRootFolders(KawarrSettings settings)
        {
            return Execute<KawarrRootFolder>("api/v3/rootfolder", settings);
        }

        public List<KawarrTag> GetTags(KawarrSettings settings)
        {
            return Execute<KawarrTag>("/api/v3/tag", settings);
        }

        public ValidationFailure Test(KawarrSettings settings)
        {
            try
            {
                GetSeries(settings);
            }
            catch (HttpException ex)
            {
                if (ex.Response.StatusCode == HttpStatusCode.Unauthorized)
                {
                    _logger.Error(ex, "API Key is invalid");
                    return new ValidationFailure("ApiKey", _localizationService.GetLocalizedString("ImportListsValidationInvalidApiKey"));
                }

                if (ex.Response.HasHttpRedirect)
                {
                    _logger.Error(ex, "Kawarr returned redirect and is invalid");
                    return new ValidationFailure("BaseUrl", _localizationService.GetLocalizedString("ImportListsKawarrValidationInvalidUrl"));
                }

                _logger.Error(ex, "Unable to connect to import list.");
                return new ValidationFailure(string.Empty, _localizationService.GetLocalizedString("ImportListsValidationUnableToConnectException", new Dictionary<string, object> { { "exceptionMessage", ex.Message } }));
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "Unable to connect to import list.");
                return new ValidationFailure(string.Empty, _localizationService.GetLocalizedString("ImportListsValidationUnableToConnectException", new Dictionary<string, object> { { "exceptionMessage", ex.Message } }));
            }

            return null;
        }

        private List<TResource> Execute<TResource>(string resource, KawarrSettings settings)
        {
            if (settings.BaseUrl.IsNullOrWhiteSpace() || settings.ApiKey.IsNullOrWhiteSpace())
            {
                return new List<TResource>();
            }

            var baseUrl = settings.BaseUrl.TrimEnd('/');

            var request = new HttpRequestBuilder(baseUrl).Resource(resource)
                .Accept(HttpAccept.Json)
                .SetHeader("X-Api-Key", settings.ApiKey)
                .Build();

            var response = _httpClient.Get(request);

            if ((int)response.StatusCode >= 300)
            {
                throw new HttpException(response);
            }

            var results = JsonConvert.DeserializeObject<List<TResource>>(response.Content);

            return results;
        }
    }
}
