using System.Collections.Generic;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using NLog;
using NzbDrone.Common.Extensions;
using NzbDrone.Common.Http;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.Indexers.Exceptions;
using NzbDrone.Core.Localization;
using NzbDrone.Core.Parser;

// Ported from Prowlarr's BakaBT definition (GPLv3).
namespace NzbDrone.Core.Indexers.BakaBT
{
    public class BakaBT : HttpIndexerBase<BakaBTSettings>
    {
        private static readonly Regex LoginKeyRegex = new(@"<input[^>]*name=""loginKey""[^>]*value=""(?<key>[^""]*)""", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex LoginErrorRegex = new(@"id=""loginError""[^>]*>(?<error>[^<]*)<|class=""error""[^>]*>(?<error>[^<]*)<", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex DownloadLinkRegex = new(@"<a[^>]*class=""download_link""[^>]*href=""(?<url>[^""]+)""|<a[^>]*href=""(?<url>[^""]+)""[^>]*class=""download_link""", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        public override string Name => "BakaBT";

        public override DownloadProtocol Protocol => DownloadProtocol.Torrent;
        public override bool SupportsRss => true;
        public override IEnumerable<FailDownloads> DefaultFailDownloads => [FailDownloads.Executables, FailDownloads.PotentiallyDangerous];

        public BakaBT(IHttpClient httpClient, IIndexerStatusService indexerStatusService, IConfigService configService, IParsingService parsingService, Logger logger, ILocalizationService localizationService)
            : base(httpClient, indexerStatusService, configService, parsingService, logger, localizationService)
        {
        }

        public override IIndexerRequestGenerator GetRequestGenerator()
        {
            return new BakaBTRequestGenerator { Settings = Settings };
        }

        public override IParseIndexerResponse GetParser()
        {
            return new BakaBTParser(Settings);
        }

        // The result list links to a details page; the torrent link is only on that page.
        public override HttpRequest GetDownloadRequest(string link)
        {
            var page = ExecuteLoggedIn(new HttpRequest(link)).GetAwaiter().GetResult();
            var url = DownloadLinkRegex.Match(page.Content).Groups["url"].Value;

            if (url.IsNullOrWhiteSpace())
            {
                throw new IndexerException(new IndexerResponse(new IndexerRequest(page.Request), page), "Unable to find the BakaBT download link");
            }

            return new HttpRequest(Settings.BaseUrl.TrimEnd('/') + "/" + url.TrimStart('/'));
        }

        protected override async Task<IndexerResponse> FetchIndexerResponse(IndexerRequest request)
        {
            var response = await base.FetchIndexerResponse(request);

            if (!LoginNeeded(response.HttpResponse))
            {
                return response;
            }

            await Login();

            var retried = await base.FetchIndexerResponse(request);

            EnsureLoggedIn(retried.HttpResponse, request.HttpRequest);

            return retried;
        }

        private static bool LoginNeeded(HttpResponse response)
        {
            return response.Content.Contains("loginForm");
        }

        private async Task<HttpResponse> ExecuteLoggedIn(HttpRequest request)
        {
            var response = await _httpClient.ExecuteAsync(Throttle(request));

            if (!LoginNeeded(response))
            {
                return response;
            }

            await Login();

            response = await _httpClient.ExecuteAsync(Throttle(request));

            return EnsureLoggedIn(response, request);
        }

        private HttpRequest Throttle(HttpRequest request)
        {
            if (request.RateLimit < RateLimit)
            {
                request.RateLimit = RateLimit;
            }

            request.RateLimitKey = Definition.Id.ToString();

            return request;
        }

        private static HttpResponse EnsureLoggedIn(HttpResponse response, HttpRequest request)
        {
            if (LoginNeeded(response))
            {
                throw new IndexerException(new IndexerResponse(new IndexerRequest(request), response), "BakaBT still asks for a login after signing in; check the credentials");
            }

            return response;
        }

        // Session cookies land in the shared HttpClient cookie container (StoreResponseCookie).
        private async Task Login()
        {
            var loginUrl = Settings.BaseUrl.TrimEnd('/') + "/login.php";

            var loginPage = Throttle(new HttpRequest(loginUrl) { StoreResponseCookie = true });
            var page = await _httpClient.ExecuteAsync(loginPage);

            var builder = new HttpRequestBuilder(loginUrl) { Method = HttpMethod.Post, AllowAutoRedirect = true };
            var key = LoginKeyRegex.Match(page.Content);

            if (key.Success)
            {
                builder.AddFormParameter("loginKey", key.Groups["key"].Value);
            }

            var request = builder
                .AddFormParameter("username", Settings.Username)
                .AddFormParameter("password", Settings.Password)
                .AddFormParameter("returnto", "/index.php")
                .Build();

            request.StoreResponseCookie = true;

            var response = await _httpClient.ExecuteAsync(Throttle(request));

            if (LoginNeeded(response))
            {
                var error = LoginErrorRegex.Match(response.Content).Groups["error"].Value.Trim();

                throw new IndexerException(new IndexerResponse(new IndexerRequest(request), response), "BakaBT login failed: {0}", error.IsNullOrWhiteSpace() ? "unknown error" : error);
            }

            _logger.Debug("BakaBT authentication succeeded");
        }
    }
}
