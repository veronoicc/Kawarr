using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using NLog;
using NzbDrone.Common.EnvironmentInfo;
using NzbDrone.Common.Http;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.Messaging.Events;

namespace NzbDrone.Core.MetadataSource.Mappings
{
    public interface IAnimeMappingService
    {
        // Message of the last failed update, null when the last update succeeded (drives a health check).
        string LastUpdateError { get; }

        void UpdateIfStale();
        AnimeIdMapping FindByAniDbId(int aid);
        List<AnimeIdMapping> FindByTvdbId(int tvdbId);
        AnimeIdMapping FindByAniListId(int id);
        AnimeIdMapping FindByMalId(int id);
        AnimeIdMapping FindByKitsuId(int id);
        List<AnimeIdMapping> FindByTmdbTvId(int id);
        AnimeIdMapping FindByImdbId(string id);
    }

    public class AnimeMappingService : IAnimeMappingService
    {
        private const string FribbUrl = "https://raw.githubusercontent.com/Fribb/anime-lists/master/anime-list-full.json";
        private const string AnimeListsUrl = "https://raw.githubusercontent.com/Anime-Lists/anime-lists/master/anime-list-master.xml";

        private static readonly TimeSpan UpdateInterval = TimeSpan.FromHours(24);

        // ";1-14;2-15;" -> the lookahead keeps the shared ';' available for the next pair
        private static readonly Regex ExplicitRegex = new Regex(@";(?<anidb>\d+)-(?<tvdb>\d+)(?:\+\d+)*(?=;)", RegexOptions.Compiled);

        private readonly IHttpClient _httpClient;
        private readonly IAnimeIdMappingRepository _repository;
        private readonly IConfigService _configService;
        private readonly IEventAggregator _eventAggregator;
        private readonly Logger _logger;
        private readonly object _updateLock = new object();

        public AnimeMappingService(IHttpClient httpClient, IAnimeIdMappingRepository repository, IConfigService configService, IEventAggregator eventAggregator, Logger logger)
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
            lock (_updateLock)
            {
                if (DateTime.UtcNow - _configService.AnimeMappingsLastDownload < UpdateInterval && _repository.HasItems())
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
            List<AnimeIdMapping> merged;

            try
            {
                // Both sources must download and parse before any row is touched.
                var fribb = ParseFribb(Download(FribbUrl));
                var animeLists = ParseAnimeLists(Download(AnimeListsUrl));

                merged = Merge(fribb, animeLists);

                if (merged.Count == 0)
                {
                    throw new InvalidOperationException("The downloaded mapping lists were empty");
                }
            }
            catch (Exception ex)
            {
                LastUpdateError = ex.Message;
                _logger.Warn(ex, "Could not update anime id mappings, keeping existing rows");

                return;
            }

            _repository.ReplaceAll(merged);
            _configService.AnimeMappingsLastDownload = DateTime.UtcNow;
            LastUpdateError = null;

            _logger.Info("Updated anime id mappings ({0} rows)", merged.Count);
        }

        public AnimeIdMapping FindByAniDbId(int aid) => _repository.FindByAniDbId(aid);

        public List<AnimeIdMapping> FindByTvdbId(int tvdbId) => _repository.FindByTvdbId(tvdbId);

        public AnimeIdMapping FindByAniListId(int id) => _repository.FindByAniListId(id);

        public AnimeIdMapping FindByMalId(int id) => _repository.FindByMalId(id);

        public AnimeIdMapping FindByKitsuId(int id) => _repository.FindByKitsuId(id);

        public List<AnimeIdMapping> FindByTmdbTvId(int id) => _repository.FindByTmdbTvId(id);

        public AnimeIdMapping FindByImdbId(string id) => _repository.FindByImdbId(id);

        private string Download(string url)
        {
            var request = new HttpRequest(url) { LogResponseContent = false, RequestTimeout = TimeSpan.FromMinutes(2), RateLimit = TimeSpan.FromSeconds(1), RateLimitKey = "github-raw" };
            request.Headers["User-Agent"] = $"Kawarr/{BuildInfo.Version}";

            return Encoding.UTF8.GetString(_httpClient.Execute(request).ResponseData);
        }

        private static Dictionary<int, FribbEntry> ParseFribb(string json)
        {
            var result = new Dictionary<int, FribbEntry>();

            using var document = JsonDocument.Parse(json);

            if (document.RootElement.ValueKind != JsonValueKind.Array)
            {
                throw new InvalidOperationException("Fribb anime list is not a JSON array");
            }

            foreach (var item in document.RootElement.EnumerateArray())
            {
                var aid = GetInt(item, "anidb_id");

                if (aid == null)
                {
                    continue;
                }

                var entry = new FribbEntry
                {
                    AniListId = GetInt(item, "anilist_id"),
                    MalId = GetInt(item, "mal_id"),
                    KitsuId = GetInt(item, "kitsu_id"),
                    TvdbId = GetInt(item, "tvdb_id"),
                    ImdbId = GetFirstString(item, "imdb_id")
                };

                if (item.TryGetProperty("themoviedb_id", out var tmdb))
                {
                    if (tmdb.ValueKind == JsonValueKind.Object)
                    {
                        entry.TmdbTvId = GetInt(tmdb, "tv");
                        entry.TmdbMovieId = tmdb.TryGetProperty("movie", out var movie) && movie.ValueKind == JsonValueKind.Array
                            ? movie.EnumerateArray().Select(m => m.ValueKind == JsonValueKind.Number ? m.GetInt32() : (int?)null).FirstOrDefault(m => m != null)
                            : GetInt(tmdb, "movie");
                    }
                    else if (tmdb.ValueKind == JsonValueKind.Number)
                    {
                        // older Fribb format: bare id, movie or tv depending on the entry type
                        var type = item.TryGetProperty("type", out var typeElement) ? typeElement.GetString() : null;

                        if (string.Equals(type, "MOVIE", StringComparison.OrdinalIgnoreCase))
                        {
                            entry.TmdbMovieId = tmdb.GetInt32();
                        }
                        else
                        {
                            entry.TmdbTvId = tmdb.GetInt32();
                        }
                    }
                }

                result[aid.Value] = entry;
            }

            return result;
        }

        private static Dictionary<int, AnimeListsEntryData> ParseAnimeLists(string xml)
        {
            var result = new Dictionary<int, AnimeListsEntryData>();
            var root = XDocument.Parse(xml).Root;

            if (root == null || root.Name.LocalName != "anime-list")
            {
                throw new InvalidOperationException("Anime-Lists master file has no <anime-list> root");
            }

            foreach (var anime in root.Elements("anime"))
            {
                if (!int.TryParse(anime.Attribute("anidbid")?.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var aid))
                {
                    continue;
                }

                var tvdbAttribute = anime.Attribute("tvdbid")?.Value;
                var tmdbSeason = anime.Attribute("tmdbseason")?.Value;

                var entry = new AnimeListsEntry
                {
                    DefaultTvdbSeason = NullIfEmpty(anime.Attribute("defaulttvdbseason")?.Value),
                    EpisodeOffset = ParseInt(anime.Attribute("episodeoffset")?.Value) ?? 0,
                    TmdbTvId = ParseInt(anime.Attribute("tmdbtv")?.Value),
                    TmdbSeason = ParseInt(tmdbSeason),
                    TmdbAbsolute = tmdbSeason == "a",
                    TmdbOffset = ParseInt(anime.Attribute("tmdboffset")?.Value) ?? 0,
                    IsMovie = tvdbAttribute == "movie",
                    Mappings = anime.Element("mapping-list")?.Elements("mapping").Select(ParseMapping).ToList() ?? new List<AnimeListsMappingRange>()
                };

                result[aid] = new AnimeListsEntryData
                {
                    Entry = entry,
                    TvdbId = ParseInt(tvdbAttribute),
                    TmdbMovieId = ParseInt(FirstOf(anime.Attribute("tmdbid")?.Value)),
                    ImdbId = NullIfEmpty(FirstOf(anime.Attribute("imdbid")?.Value))
                };
            }

            return result;
        }

        private static AnimeListsMappingRange ParseMapping(XElement mapping)
        {
            return new AnimeListsMappingRange
            {
                AniDbSeason = ParseInt(mapping.Attribute("anidbseason")?.Value) ?? 0,
                TvdbSeason = ParseInt(mapping.Attribute("tvdbseason")?.Value),
                TmdbSeason = ParseInt(mapping.Attribute("tmdbseason")?.Value),
                Start = ParseInt(mapping.Attribute("start")?.Value),
                End = ParseInt(mapping.Attribute("end")?.Value),
                Offset = ParseInt(mapping.Attribute("offset")?.Value) ?? 0,
                Explicit = ExplicitRegex.Matches(mapping.Value)
                                        .Cast<Match>()
                                        .GroupBy(m => int.Parse(m.Groups["anidb"].Value, CultureInfo.InvariantCulture))
                                        .ToDictionary(g => g.Key, g => int.Parse(g.First().Groups["tvdb"].Value, CultureInfo.InvariantCulture))
            };
        }

        private static List<AnimeIdMapping> Merge(Dictionary<int, FribbEntry> fribb, Dictionary<int, AnimeListsEntryData> animeLists)
        {
            return fribb.Keys.Union(animeLists.Keys).OrderBy(aid => aid).Select(aid =>
            {
                fribb.TryGetValue(aid, out var f);
                animeLists.TryGetValue(aid, out var a);

                var tmdbMovieId = f?.TmdbMovieId ?? a?.TmdbMovieId;
                var entry = a?.Entry ?? new AnimeListsEntry();
                entry.IsMovie |= f?.TmdbMovieId != null;

                return new AnimeIdMapping
                {
                    AniDbId = aid,
                    AniListId = f?.AniListId,
                    MalId = f?.MalId,
                    KitsuId = f?.KitsuId,
                    TvdbId = f?.TvdbId ?? a?.TvdbId,
                    TmdbTvId = f?.TmdbTvId ?? entry.TmdbTvId,
                    TmdbMovieId = tmdbMovieId,
                    ImdbId = f?.ImdbId ?? a?.ImdbId,
                    AnimeListsMapping = entry
                };
            }).ToList();
        }

        private static int? GetInt(JsonElement element, string name)
        {
            if (!element.TryGetProperty(name, out var value))
            {
                return null;
            }

            return value.ValueKind switch
            {
                JsonValueKind.Number when value.TryGetInt32(out var number) => number,
                JsonValueKind.String when int.TryParse(value.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) => parsed,
                _ => null
            };
        }

        private static string GetFirstString(JsonElement element, string name)
        {
            if (!element.TryGetProperty(name, out var value))
            {
                return null;
            }

            if (value.ValueKind == JsonValueKind.Array)
            {
                return value.EnumerateArray().Select(v => v.GetString()).FirstOrDefault(v => !string.IsNullOrEmpty(v));
            }

            return value.ValueKind == JsonValueKind.String ? NullIfEmpty(value.GetString()) : null;
        }

        private static int? ParseInt(string value)
        {
            return int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var result) ? result : null;
        }

        private static string FirstOf(string commaSeparated)
        {
            return commaSeparated?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault();
        }

        private static string NullIfEmpty(string value)
        {
            return string.IsNullOrWhiteSpace(value) ? null : value;
        }

        private class FribbEntry
        {
            public int? AniListId { get; set; }
            public int? MalId { get; set; }
            public int? KitsuId { get; set; }
            public int? TvdbId { get; set; }
            public int? TmdbTvId { get; set; }
            public int? TmdbMovieId { get; set; }
            public string ImdbId { get; set; }
        }

        private class AnimeListsEntryData
        {
            public AnimeListsEntry Entry { get; set; }
            public int? TvdbId { get; set; }
            public int? TmdbMovieId { get; set; }
            public string ImdbId { get; set; }
        }
    }
}
