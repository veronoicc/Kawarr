using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml;
using NLog;
using NzbDrone.Common.EnvironmentInfo;
using NzbDrone.Common.Http;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.Messaging.Events;
using NzbDrone.Core.Parser;

namespace NzbDrone.Core.MetadataSource.AniDb
{
    public interface IAniDbTitlesService
    {
        // Message of the last failed update, null when the last update succeeded (drives a health check).
        string LastUpdateError { get; }

        void UpdateIfStale();
        List<AniDbTitle> Search(string term, int limit);
        List<AniDbTitle> GetTitles(int aniDbId);
    }

    public class AniDbTitlesService : IAniDbTitlesService
    {
        private const string TitlesUrl = "https://anidb.net/api/anime-titles.xml.gz";
        private const string OfflineDatabaseUrl = "https://github.com/manami-project/anime-offline-database/releases/latest/download/anime-offline-database-minified.json";

        private static readonly TimeSpan UpdateInterval = TimeSpan.FromHours(24);
        private static readonly Regex AniDbSourceRegex = new Regex(@"anidb\.net/(?:a|anime)/(?<aid>\d+)", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private readonly IHttpClient _httpClient;
        private readonly IAniDbTitlesRepository _repository;
        private readonly IConfigService _configService;
        private readonly IEventAggregator _eventAggregator;
        private readonly Logger _logger;
        private readonly object _updateLock = new object();

        public AniDbTitlesService(IHttpClient httpClient, IAniDbTitlesRepository repository, IConfigService configService, IEventAggregator eventAggregator, Logger logger)
        {
            _httpClient = httpClient;
            _repository = repository;
            _configService = configService;
            _eventAggregator = eventAggregator;
            _logger = logger;
        }

        public string LastUpdateError { get; private set; }

        public void UpdateIfStale()
        {
            // The startup handler and the scheduled task both run this on a fresh install; the second must see the first's timestamp.
            lock (_updateLock)
            {
                if (DateTime.UtcNow - _configService.AniDbTitlesLastDownload < UpdateInterval && _repository.HasItems())
                {
                    return;
                }

                try
                {
                    Update();
                }
                finally
                {
                    _eventAggregator.PublishEvent(new ReferenceDataUpdatedEvent());
                }
            }
        }

        private void Update()
        {
            List<AniDbTitle> titles;

            try
            {
                titles = DownloadAniDbDump();
            }
            catch (Exception ex)
            {
                _logger.Warn(ex, "AniDB titles dump unavailable, falling back to anime-offline-database");

                try
                {
                    titles = DownloadOfflineDatabase();
                }
                catch (Exception fallbackEx)
                {
                    LastUpdateError = fallbackEx.Message;
                    _logger.Warn(fallbackEx, "Could not update AniDB titles, keeping existing rows");

                    return;
                }
            }

            if (titles.Count == 0)
            {
                LastUpdateError = "The downloaded titles list was empty";
                _logger.Warn("Downloaded AniDB titles list was empty, keeping existing rows");

                return;
            }

            _repository.ReplaceAll(titles);
            _configService.AniDbTitlesLastDownload = DateTime.UtcNow;
            LastUpdateError = null;

            _logger.Info("Updated AniDB titles ({0} rows)", titles.Count);
        }

        public List<AniDbTitle> Search(string term, int limit)
        {
            var clean = term.CleanSeriesTitle();

            if (string.IsNullOrWhiteSpace(clean))
            {
                return new List<AniDbTitle>();
            }

            return _repository.FindByCleanTitleContaining(clean, Math.Max(limit * 20, 200))
                              .Select(t => new { Title = t, Rank = Rank(t, clean) })
                              .GroupBy(x => x.Title.AniDbId)
                              .Select(g => g.OrderBy(x => x.Rank).ThenBy(x => x.Title.Type == "main" ? 0 : 1).First())
                              .OrderBy(x => x.Rank)
                              .ThenBy(x => x.Title.AniDbId)
                              .Take(limit)
                              .Select(x => x.Title)
                              .ToList();
        }

        public List<AniDbTitle> GetTitles(int aniDbId)
        {
            return _repository.FindByAniDbId(aniDbId);
        }

        public static List<AniDbTitle> ParseDump(Stream xml)
        {
            var titles = new List<AniDbTitle>();
            var settings = new XmlReaderSettings { IgnoreWhitespace = true, DtdProcessing = DtdProcessing.Prohibit };
            var aid = 0;
            var sawRoot = false;

            using var reader = XmlReader.Create(xml, settings);

            while (!reader.EOF)
            {
                if (reader.NodeType == XmlNodeType.Element)
                {
                    if (reader.Name == "animetitles")
                    {
                        sawRoot = true;
                    }
                    else if (reader.Name == "anime")
                    {
                        int.TryParse(reader.GetAttribute("aid"), out aid);
                    }
                    else if (reader.Name == "title" && aid > 0)
                    {
                        var language = reader.GetAttribute("xml:lang");
                        var type = reader.GetAttribute("type");

                        // ReadElementContentAsString already moves to the next node, so do not Read() again
                        titles.Add(CreateTitle(aid, reader.ReadElementContentAsString(), language, type));
                        continue;
                    }
                }

                reader.Read();
            }

            if (!sawRoot)
            {
                throw new AniDbException("The AniDB titles dump has no <animetitles> element");
            }

            return titles;
        }

        private List<AniDbTitle> DownloadAniDbDump()
        {
            var request = new HttpRequest(TitlesUrl) { LogResponseContent = false, RateLimit = TimeSpan.FromSeconds(1), RateLimitKey = "anidb-titles" };
            request.Headers["User-Agent"] = $"Kawarr/{BuildInfo.Version}";

            var data = _httpClient.Execute(request).ResponseData;

            // The dump is a .gz file; a Content-Encoding: gzip response has already been decoded by the dispatcher.
            using var stream = IsGzip(data)
                ? new GZipStream(new MemoryStream(data), CompressionMode.Decompress)
                : (Stream)new MemoryStream(data);

            return ParseDump(stream);
        }

        private List<AniDbTitle> DownloadOfflineDatabase()
        {
            var request = new HttpRequest(OfflineDatabaseUrl) { LogResponseContent = false, RequestTimeout = TimeSpan.FromMinutes(5), RateLimit = TimeSpan.FromSeconds(1), RateLimitKey = "anidb-titles" };
            request.Headers["User-Agent"] = $"Kawarr/{BuildInfo.Version}";

            var data = _httpClient.Execute(request).ResponseData;

            using var document = JsonDocument.Parse(data);

            var titles = new List<AniDbTitle>();

            foreach (var entry in document.RootElement.GetProperty("data").EnumerateArray())
            {
                var aid = entry.GetProperty("sources")
                               .EnumerateArray()
                               .Select(s => AniDbSourceRegex.Match(s.GetString() ?? string.Empty))
                               .Where(m => m.Success)
                               .Select(m => int.Parse(m.Groups["aid"].Value))
                               .FirstOrDefault();

                if (aid == 0)
                {
                    continue;
                }

                titles.Add(CreateTitle(aid, entry.GetProperty("title").GetString(), "x-jat", "main"));

                if (entry.TryGetProperty("synonyms", out var synonyms))
                {
                    foreach (var synonym in synonyms.EnumerateArray())
                    {
                        titles.Add(CreateTitle(aid, synonym.GetString(), "x-unk", "syn"));
                    }
                }
            }

            return titles;
        }

        private static bool IsGzip(byte[] data)
        {
            return data != null && data.Length > 2 && data[0] == 0x1f && data[1] == 0x8b;
        }

        private static AniDbTitle CreateTitle(int aid, string title, string language, string type)
        {
            return new AniDbTitle
            {
                AniDbId = aid,
                Title = title ?? string.Empty,
                Language = language ?? string.Empty,
                Type = type ?? string.Empty,
                CleanTitle = title.CleanSeriesTitle() ?? string.Empty
            };
        }

        private static int Rank(AniDbTitle title, string cleanTerm)
        {
            if (title.CleanTitle == cleanTerm)
            {
                return 0;
            }

            return title.CleanTitle.StartsWith(cleanTerm, StringComparison.Ordinal) ? 1 : 2;
        }
    }
}
