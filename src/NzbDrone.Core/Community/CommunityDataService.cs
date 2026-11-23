using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using NLog;
using NzbDrone.Common.EnvironmentInfo;
using NzbDrone.Common.Http;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.Lifecycle;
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

        // Empty when the feature is disabled; null when it is enabled but no valid copy is stored yet (callers keep their state then).
        List<CommunityWatchOrder> GetWatchOrders();
    }

    public class CommunityDataService : ICommunityDataService, IExecute<RefreshCommunityDataCommand>, IHandle<ApplicationStartedEvent>
    {
        private const string BadReleasesFile = "bad-releases.json";
        private const string WatchOrdersFile = "watch-orders.json";

        private static readonly TimeSpan UpdateInterval = TimeSpan.FromHours(24);
        private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

        private readonly IHttpClient _httpClient;
        private readonly ICommunityDataRepository _repository;
        private readonly IConfigService _configService;
        private readonly IManageCommandQueue _commandQueueManager;
        private readonly IEventAggregator _eventAggregator;
        private readonly Logger _logger;

        private readonly object _lock = new();
        private readonly Dictionary<string, object> _parsed = new();

        public CommunityDataService(IHttpClient httpClient,
                                    ICommunityDataRepository repository,
                                    IConfigService configService,
                                    IManageCommandQueue commandQueueManager,
                                    IEventAggregator eventAggregator,
                                    Logger logger)
        {
            _httpClient = httpClient;
            _repository = repository;
            _configService = configService;
            _commandQueueManager = commandQueueManager;
            _eventAggregator = eventAggregator;
            _logger = logger;
        }

        public string LastUpdateError { get; private set; }

        public void Execute(RefreshCommunityDataCommand message) => Update(message.Trigger == CommandTrigger.Manual);

        public void UpdateIfStale() => Update(false);

        public void Handle(ApplicationStartedEvent message)
        {
            var baseUrl = BaseUrl();

            if (baseUrl != null && (_repository.FindByKey(baseUrl + BadReleasesFile) == null || _repository.FindByKey(baseUrl + WatchOrdersFile) == null))
            {
                _commandQueueManager.Push(new RefreshCommunityDataCommand());
            }
        }

        public BadReleaseList GetBadReleases()
        {
            var baseUrl = BaseUrl();

            return baseUrl == null ? new BadReleaseList() : Load(baseUrl + BadReleasesFile, ParseBadReleases) ?? new BadReleaseList();
        }

        public List<CommunityWatchOrder> GetWatchOrders()
        {
            var baseUrl = BaseUrl();

            return baseUrl == null ? new List<CommunityWatchOrder>() : Load(baseUrl + WatchOrdersFile, ParseWatchOrders)?.Orders;
        }

        // Normalized base URL with trailing slash; null when the feature is disabled.
        private string BaseUrl()
        {
            var url = _configService.CommunityDataUrl?.Trim();

            if (string.IsNullOrEmpty(url))
            {
                return null;
            }

            return url.EndsWith('/') ? url : url + "/";
        }

        private void Update(bool force)
        {
            var baseUrl = BaseUrl();

            if (baseUrl == null)
            {
                LastUpdateError = null;
                _eventAggregator.PublishEvent(new CommunityDataUpdatedEvent());
                return;
            }

            var errors = new List<string>();

            Refresh(baseUrl + BadReleasesFile, ParseBadReleases, force, errors);
            Refresh(baseUrl + WatchOrdersFile, ParseWatchOrders, force, errors);

            LastUpdateError = errors.Count == 0 ? null : string.Join("; ", errors);

            lock (_lock)
            {
                _parsed.Clear();
            }

            _eventAggregator.PublishEvent(new CommunityDataUpdatedEvent());
        }

        private void Refresh<T>(string url, Func<string, T> parse, bool force, List<string> errors)
        {
            var existing = _repository.FindByKey(url);

            if (!force && existing != null && DateTime.UtcNow - existing.FetchedAt < UpdateInterval)
            {
                return;
            }

            try
            {
                var request = new HttpRequest(url) { LogResponseContent = false, RequestTimeout = TimeSpan.FromMinutes(1), RateLimit = TimeSpan.FromSeconds(1), RateLimitKey = "github-raw" };
                request.Headers["User-Agent"] = $"Kawarr/{BuildInfo.Version}";

                var json = Encoding.UTF8.GetString(_httpClient.Execute(request).ResponseData);

                // Validate before touching the stored copy: a bad download never replaces the last good data.
                parse(json);

                _repository.UpsertByKey(new CommunityDataEntry { Key = url, Json = json, FetchedAt = DateTime.UtcNow });
            }
            catch (Exception ex)
            {
                errors.Add($"{url}: {ex.Message}");
                _logger.Warn(ex, "Could not update community data {0}, keeping last good copy", url);
            }
        }

        private T Load<T>(string url, Func<string, T> parse)
            where T : class
        {
            lock (_lock)
            {
                if (_parsed.TryGetValue(url, out var cached))
                {
                    return (T)cached;
                }

                var entry = _repository.FindByKey(url);

                if (entry == null)
                {
                    return null;
                }

                try
                {
                    var result = parse(entry.Json);
                    _parsed[url] = result;
                    return result;
                }
                catch (Exception ex)
                {
                    _logger.Warn(ex, "Stored community data {0} is invalid", url);
                    return null;
                }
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
