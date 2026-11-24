using System;
using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using NLog;
using NzbDrone.Common.EnvironmentInfo;
using NzbDrone.Common.Http;
using NzbDrone.Common.Options;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.Exceptions;
using NzbDrone.Core.Messaging.Events;

namespace NzbDrone.Core.MetadataSource.AniDb
{
    public interface IAniDbHttpClient
    {
        // True once AniDB answered "Client Values Missing or Invalid"; drives a health check.
        bool ClientRejected { get; }

        string GetAnimeXml(int aniDbId);
    }

    public class AniDbHttpClient : IAniDbHttpClient
    {
        private const string ClientName = "kawarrhttp";
        private const int ClientVersion = 1;

        private static readonly TimeSpan CacheLifetime = TimeSpan.FromHours(24);
        private static readonly TimeSpan BanDuration = TimeSpan.FromHours(24);
        private static readonly Regex ErrorRegex = new Regex(@"^\s*(?:<\?xml[^>]*\?>\s*)?<error[^>]*>\s*(?<message>.*?)\s*</error>", RegexOptions.Compiled | RegexOptions.Singleline | RegexOptions.IgnoreCase);

        // ponytail: one lock object per aid is kept for the process lifetime; fine for a few thousand aids, prune if it ever matters.
        private readonly ConcurrentDictionary<int, object> _locks = new ConcurrentDictionary<int, object>();

        // In-memory negative cache so dangling relations are not re-requested within 24 h.
        private readonly ConcurrentDictionary<int, DateTime> _notFound = new ConcurrentDictionary<int, DateTime>();

        private readonly IHttpClient _httpClient;
        private readonly IAniDbCacheRepository _cache;
        private readonly IConfigService _configService;
        private readonly IEventAggregator _eventAggregator;
        private readonly ReferenceDataOptions _urls;
        private readonly Logger _logger;

        public AniDbHttpClient(IHttpClient httpClient, IAniDbCacheRepository cache, IConfigService configService, IEventAggregator eventAggregator, IOptions<ReferenceDataOptions> options, Logger logger)
        {
            _httpClient = httpClient;
            _cache = cache;
            _configService = configService;
            _eventAggregator = eventAggregator;
            _urls = options.Value;
            _logger = logger;
        }

        public bool ClientRejected { get; private set; }

        public string GetAnimeXml(int aniDbId)
        {
            // Single flight per aid: concurrent callers wait here and then find the fresh cache row.
            lock (_locks.GetOrAdd(aniDbId, _ => new object()))
            {
                var cached = _cache.FindByAniDbId(aniDbId);

                if (cached != null && DateTime.UtcNow - cached.FetchedAt < CacheLifetime)
                {
                    return cached.GetXml();
                }

                var bannedUntil = _configService.AniDbBannedUntil;

                if (bannedUntil > DateTime.UtcNow)
                {
                    if (cached != null)
                    {
                        _logger.Debug("AniDB ban active until {0:u}, serving stale cache for {1}", bannedUntil, aniDbId);
                        return cached.GetXml();
                    }

                    throw new AniDbBannedException(bannedUntil);
                }

                if (_notFound.TryGetValue(aniDbId, out var notFoundAt) && DateTime.UtcNow - notFoundAt < CacheLifetime)
                {
                    throw new SeriesNotFoundException(aniDbId, "AniDB anime {0} was not found", aniDbId);
                }

                string xml;

                try
                {
                    xml = Fetch(aniDbId);
                }
                catch (SeriesNotFoundException)
                {
                    _notFound[aniDbId] = DateTime.UtcNow;

                    throw;
                }

                _cache.UpsertByAniDbId(AniDbCache.Create(aniDbId, xml, DateTime.UtcNow));

                return xml;
            }
        }

        private string Fetch(int aniDbId)
        {
            var request = new HttpRequest($"{_urls.AniDbHttpApiUrl}?request=anime&client={ClientName}&clientver={ClientVersion}&protover=1&aid={aniDbId}")
            {
                RateLimit = TimeSpan.FromMilliseconds(2500),
                RateLimitKey = "anidb-http",
                LogResponseContent = false
            };

            request.Headers["User-Agent"] = $"Kawarr/{BuildInfo.Version}";

            _logger.Debug("Fetching AniDB anime {0}", aniDbId);

            var content = _httpClient.Execute(request).Content;

            var error = ErrorRegex.Match(content);

            if (error.Success)
            {
                throw MapError(aniDbId, error.Groups["message"].Value);
            }

            if (!content.Contains("<anime", StringComparison.Ordinal))
            {
                throw new AniDbException("Unexpected response from AniDB (no <anime> element)");
            }

            ClientRejected = false;

            return content;
        }

        private Exception MapError(int aniDbId, string message)
        {
            if (message.Equals("Banned", StringComparison.OrdinalIgnoreCase))
            {
                var until = DateTime.UtcNow + BanDuration;
                _configService.AniDbBannedUntil = until;
                _logger.Warn("AniDB banned this client, backing off until {0:u}", until);
                _eventAggregator.PublishEvent(new ReferenceDataUpdatedEvent());

                return new AniDbBannedException(until);
            }

            if (message.Equals("Anime not found", StringComparison.OrdinalIgnoreCase))
            {
                return new SeriesNotFoundException(aniDbId, "AniDB anime {0} was not found", aniDbId);
            }

            if (message.Equals("Client Values Missing or Invalid", StringComparison.OrdinalIgnoreCase))
            {
                ClientRejected = true;
                _eventAggregator.PublishEvent(new ReferenceDataUpdatedEvent());

                return new AniDbClientException();
            }

            return new AniDbException($"AniDB error: {message}");
        }
    }
}
