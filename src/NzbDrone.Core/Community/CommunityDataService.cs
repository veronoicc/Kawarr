using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using NLog;
using NzbDrone.Common.EnvironmentInfo;
using NzbDrone.Common.Http;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.Messaging.Commands;
using NzbDrone.Core.Messaging.Events;

namespace NzbDrone.Core.Community
{
    public class RefreshCommunityDataCommand : Command
    {
        public override bool SendUpdatesToClient => false;
    }

    public class CommunityDataUpdatedEvent : NzbDrone.Common.Messaging.IEvent
    {
    }

    public interface ICommunityDataService
    {
        // Message of the last failed update, null when the last update succeeded or the feature is disabled (drives a health check).
        string LastUpdateError { get; }

        void UpdateIfStale();
        BadReleaseList GetBadReleases();
        List<CommunityWatchOrder> GetWatchOrders();
    }

    public class CommunityDataService : ICommunityDataService, IExecute<RefreshCommunityDataCommand>
    {
        private const string BadReleasesKey = "bad-releases";
        private const string WatchOrdersKey = "watch-orders";

        private static readonly TimeSpan UpdateInterval = TimeSpan.FromHours(24);
        private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

        private readonly IHttpClient _httpClient;
        private readonly ICommunityDataRepository _repository;
        private readonly IConfigService _configService;
        private readonly IEventAggregator _eventAggregator;
        private readonly Logger _logger;

        private readonly object _lock = new();
        private BadReleaseList _badReleases;
        private List<CommunityWatchOrder> _watchOrders;

        public CommunityDataService(IHttpClient httpClient, ICommunityDataRepository repository, IConfigService configService, IEventAggregator eventAggregator, Logger logger)
        {
            _httpClient = httpClient;
            _repository = repository;
            _configService = configService;
            _eventAggregator = eventAggregator;
            _logger = logger;
        }

        public string LastUpdateError { get; private set; }

        public void Execute(RefreshCommunityDataCommand message) => UpdateIfStale();

        public void UpdateIfStale()
        {
            var baseUrl = _configService.CommunityDataUrl;

            if (string.IsNullOrWhiteSpace(baseUrl))
            {
                LastUpdateError = null;
                _eventAggregator.PublishEvent(new CommunityDataUpdatedEvent());
                return;
            }

            if (!baseUrl.EndsWith('/'))
            {
                baseUrl += "/";
            }

            var errors = new List<string>();

            Refresh(baseUrl, BadReleasesKey, ParseBadReleases, errors);
            Refresh(baseUrl, WatchOrdersKey, ParseWatchOrders, errors);

            LastUpdateError = errors.Count == 0 ? null : string.Join("; ", errors);

            lock (_lock)
            {
                _badReleases = null;
                _watchOrders = null;
            }

            _eventAggregator.PublishEvent(new CommunityDataUpdatedEvent());
        }

        public BadReleaseList GetBadReleases()
        {
            if (string.IsNullOrWhiteSpace(_configService.CommunityDataUrl))
            {
                return new BadReleaseList();
            }

            lock (_lock)
            {
                return _badReleases ??= Load(BadReleasesKey, ParseBadReleases) ?? new BadReleaseList();
            }
        }

        public List<CommunityWatchOrder> GetWatchOrders()
        {
            if (string.IsNullOrWhiteSpace(_configService.CommunityDataUrl))
            {
                return new List<CommunityWatchOrder>();
            }

            lock (_lock)
            {
                return _watchOrders ??= Load(WatchOrdersKey, ParseWatchOrders)?.Orders ?? new List<CommunityWatchOrder>();
            }
        }

        private void Refresh<T>(string baseUrl, string key, Func<string, T> parse, List<string> errors)
        {
            var existing = _repository.FindByKey(key);

            if (existing != null && DateTime.UtcNow - existing.FetchedAt < UpdateInterval)
            {
                return;
            }

            try
            {
                var request = new HttpRequest($"{baseUrl}{key}.json") { LogResponseContent = false, RequestTimeout = TimeSpan.FromMinutes(1), RateLimit = TimeSpan.FromSeconds(1), RateLimitKey = "github-raw" };
                request.Headers["User-Agent"] = $"Kawarr/{BuildInfo.Version}";

                var json = Encoding.UTF8.GetString(_httpClient.Execute(request).ResponseData);

                // Validate before touching the stored copy: a bad download never replaces the last good data.
                parse(json);

                _repository.UpsertByKey(new CommunityDataEntry { Key = key, Json = json, FetchedAt = DateTime.UtcNow });
            }
            catch (Exception ex)
            {
                errors.Add($"{key}.json: {ex.Message}");
                _logger.Warn(ex, "Could not update community data {0}, keeping last good copy", key);
            }
        }

        private T Load<T>(string key, Func<string, T> parse)
            where T : class
        {
            var entry = _repository.FindByKey(key);

            if (entry == null)
            {
                return null;
            }

            try
            {
                return parse(entry.Json);
            }
            catch (Exception ex)
            {
                _logger.Warn(ex, "Stored community data {0} is invalid", key);
                return null;
            }
        }

        private static BadReleaseList ParseBadReleases(string json)
        {
            var list = JsonSerializer.Deserialize<BadReleaseList>(json, JsonOptions);

            RequireVersion1(list?.Version);

            if (list.Groups == null || list.TitlePatterns == null || list.InfoHashes == null || list.Groups.Concat(list.TitlePatterns).Concat(list.InfoHashes).Any(string.IsNullOrWhiteSpace))
            {
                throw new JsonException("groups, titlePatterns and infoHashes must be arrays of non-empty strings");
            }

            return list;
        }

        private static CommunityWatchOrderFile ParseWatchOrders(string json)
        {
            var file = JsonSerializer.Deserialize<CommunityWatchOrderFile>(json, JsonOptions);

            RequireVersion1(file?.Version);

            if (file.Orders == null || file.Orders.Any(o => o == null || string.IsNullOrWhiteSpace(o.Id) || string.IsNullOrWhiteSpace(o.Name) || o.AniDbIds == null || o.Items == null || o.Items.Any(i => i == null || i.Aid <= 0 || string.IsNullOrWhiteSpace(i.Ep))))
            {
                throw new JsonException("orders must have id, name, anidbIds and items with aid and ep");
            }

            return file;
        }

        private static void RequireVersion1(int? version)
        {
            if (version != 1)
            {
                throw new JsonException($"Unsupported community data version {version?.ToString() ?? "(missing)"}, expected 1");
            }
        }
    }
}
