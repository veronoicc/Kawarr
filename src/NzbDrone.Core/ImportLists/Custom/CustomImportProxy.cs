using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;

using FluentValidation.Results;

using Newtonsoft.Json;

using NLog;

using NzbDrone.Common.Extensions;
using NzbDrone.Common.Http;
using NzbDrone.Core.Localization;

namespace NzbDrone.Core.ImportLists.Custom
{
    public interface ICustomImportProxy
    {
        List<int> GetAniDbIds(CustomSettings settings);
        ValidationFailure Test(CustomSettings settings);
    }

    public class CustomImportProxy : ICustomImportProxy
    {
        private readonly IHttpClient _httpClient;
        private readonly ILocalizationService _localizationService;
        private readonly Logger _logger;

        public CustomImportProxy(IHttpClient httpClient, ILocalizationService localizationService, Logger logger)
        {
            _httpClient = httpClient;
            _localizationService = localizationService;
            _logger = logger;
        }

        public List<int> GetAniDbIds(CustomSettings settings)
        {
            return Execute(settings);
        }

        public ValidationFailure Test(CustomSettings settings)
        {
            try
            {
                GetAniDbIds(settings);
            }
            catch (HttpException ex)
            {
                if (ex.Response.StatusCode == HttpStatusCode.Unauthorized)
                {
                    _logger.Error(ex, "There was an authorization issue. We cannot get the list from the provider.");
                    return new ValidationFailure("BaseUrl", _localizationService.GetLocalizedString("ImportListsCustomListValidationAuthenticationFailure"));
                }

                _logger.Error(ex, "Unable to connect to import list.");
                return new ValidationFailure("BaseUrl",  _localizationService.GetLocalizedString("ImportListsCustomListValidationConnectionError", new Dictionary<string, object> { { "exceptionStatusCode", ex.Response.StatusCode } }));
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "Unable to connect to import list.");
                return new ValidationFailure(string.Empty, _localizationService.GetLocalizedString("ImportListsValidationUnableToConnectException", new Dictionary<string, object> { { "exceptionMessage", ex.Message } }));
            }

            return null;
        }

        // A JSON array of AniDB ids, or plain text with one AniDB id per line (blank lines and '#' comments ignored).
        // Malformed lines are skipped with a warning so one typo does not fail the whole list.
        public static List<int> ParseAniDbIds(string content, Logger logger)
        {
            content = content.Trim();

            if (content.StartsWith('['))
            {
                return JsonConvert.DeserializeObject<List<int>>(content);
            }

            var ids = new List<int>();

            foreach (var line in content.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith('#')))
            {
                if (int.TryParse(line, NumberStyles.None, CultureInfo.InvariantCulture, out var id) && id > 0)
                {
                    ids.Add(id);
                }
                else
                {
                    logger.Warn("Skipping malformed AniDB id line in custom list: '{0}'", line);
                }
            }

            return ids;
        }

        private List<int> Execute(CustomSettings settings)
        {
            if (settings.BaseUrl.IsNullOrWhiteSpace())
            {
                return new List<int>();
            }

            var baseUrl = settings.BaseUrl.TrimEnd('/');
            var request = new HttpRequestBuilder(baseUrl).AllowRedirect().Build();
            var response = _httpClient.Get(request);

            return ParseAniDbIds(response.Content, _logger);
        }
    }
}
