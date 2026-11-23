using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using NLog;
using NzbDrone.Common.Http;
using NzbDrone.Common.Serializer;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.Notifications.Emby
{
    public class MediaBrowserProxy
    {
        private const int IdChunkSize = 50;
        private const int PlayedPageSize = 100;

        private readonly IHttpClient _httpClient;
        private readonly Logger _logger;

        public MediaBrowserProxy(IHttpClient httpClient, Logger logger)
        {
            _httpClient = httpClient;
            _logger = logger;
        }

        public void TestConnection(MediaBrowserSettings settings)
        {
            var path = "/System/Configuration";
            var request = BuildRequest(path, settings).Build();

            SendWithTokenFallback(request, _httpClient.Get);
            _logger.Trace("Connection test succeeded");
        }

        public void Notify(MediaBrowserSettings settings, string title, string message)
        {
            var path = "/Notifications/Admin";
            var request = BuildRequest(path, settings).Build();
            request.Headers.ContentType = "application/json";
            request.LogHttpError = false;

            request.SetContent(new
                           {
                               Name = title,
                               Description = message,
                               ImageUrl = "https://git.sapphic.world/Kawarr/Kawarr/raw/branch/main/Logo/64.png"
                           }.ToJson());

            ProcessRequest(request);
        }

        public HashSet<string> GetPaths(MediaBrowserSettings settings, Series series)
        {
            var path = "/Items";

            var request = BuildRequest(path, settings)
                .AddQueryParam("recursive", "true")
                .AddQueryParam("includeItemTypes", "Series")
                .AddQueryParam("fields", "Path,ProviderIds")
                .AddQueryParam("years", series.Year)
                .Build();

            try
            {
                var paths = ProcessGetRequest<MediaBrowserItems>(request).Items.GroupBy(item =>
                {
                    if (item is { ProviderIds.Tvdb: int tvdbid } && tvdbid != 0 && tvdbid == series.TvdbId)
                    {
                        return MediaBrowserMatchQuality.Id;
                    }

                    if (item is { ProviderIds.Imdb: string imdbid } && imdbid == series.ImdbId)
                    {
                        return MediaBrowserMatchQuality.Id;
                    }

                    if (item is { ProviderIds.Tmdb: int tmdbid } && tmdbid != 0 && tmdbid == series.TmdbId)
                    {
                        return MediaBrowserMatchQuality.Id;
                    }

                    if (item is { Name: var name } && name == series.Title)
                    {
                        return MediaBrowserMatchQuality.Name;
                    }

                    return MediaBrowserMatchQuality.None;
                },
                    item => item.Path).OrderBy(group => (int)group.Key).First();

                if (paths.Key == MediaBrowserMatchQuality.None)
                {
                    _logger.Trace("Could not find series by name");

                    return new HashSet<string>();
                }

                _logger.Trace("Found series by name/id: {0}", string.Join(" ", paths));

                return paths.ToHashSet();
            }
            catch (InvalidOperationException)
            {
                _logger.Trace("Could not find series by name.");

                return new HashSet<string>();
            }
        }

        public void Update(MediaBrowserSettings settings, string seriesPath, string updateType)
        {
            var path = "/Library/Media/Updated";
            var request = BuildRequest(path, settings).Build();
            request.Headers.ContentType = "application/json";

            request.SetContent(new
            {
                Updates = new[]
                {
                    new
                    {
                        Path = seriesPath,
                        UpdateType = updateType
                    }
                }
            }.ToJson());

            ProcessRequest(request);
        }

        public virtual List<MediaBrowserItem> GetLibraryItems(MediaBrowserSettings settings)
        {
            var request = BuildRequest("/Items", settings)
                .AddQueryParam("recursive", "true")
                .AddQueryParam("includeItemTypes", "Series,Episode,Movie")
                .AddQueryParam("fields", "Path,ProviderIds")
                .AddQueryParam("enableImages", "false")
                .AddQueryParam("enableUserData", "false")
                .Build();

            return ProcessGetRequest<MediaBrowserItems>(request).Items ?? new List<MediaBrowserItem>();
        }

        // Items the user finished since `since` (everything when null), newest play first. Item date filters (MinDateLastSaved...) follow metadata saves, not plays,
        // so the play date is read from the user data and paging stops at the first play older than `since`.
        public virtual List<MediaBrowserItem> GetPlayedItems(MediaBrowserSettings settings, DateTime? since)
        {
            var result = new List<MediaBrowserItem>();
            var cutoff = since?.ToUniversalTime();

            for (var start = 0; ; start += PlayedPageSize)
            {
                var request = BuildRequest($"/Users/{settings.UserId}/Items", settings)
                    .AddQueryParam("recursive", "true")
                    .AddQueryParam("includeItemTypes", "Episode,Movie")
                    .AddQueryParam("isPlayed", "true")
                    .AddQueryParam("fields", "Path")
                    .AddQueryParam("enableImages", "false")
                    .AddQueryParam("enableUserData", "true")
                    .AddQueryParam("sortBy", "DatePlayed")
                    .AddQueryParam("sortOrder", "Descending")
                    .AddQueryParam("startIndex", start)
                    .AddQueryParam("limit", PlayedPageSize)
                    .Build();

                var page = ProcessGetRequest<MediaBrowserItems>(request).Items ?? new List<MediaBrowserItem>();

                foreach (var item in page)
                {
                    var played = item.UserData?.LastPlayedDate?.ToUniversalTime();

                    if (cutoff.HasValue && (played == null || played < cutoff))
                    {
                        return result;
                    }

                    result.Add(item);
                }

                if (page.Count < PlayedPageSize)
                {
                    return result;
                }
            }
        }

        public virtual string CreateCollection(MediaBrowserSettings settings, string name, IEnumerable<string> itemIds)
        {
            var chunks = itemIds.Chunk(IdChunkSize).ToList();
            var request = BuildRequest("/Collections", settings)
                .Post()
                .AddQueryParam("name", name)
                .AddQueryParam("ids", string.Join(",", chunks.FirstOrDefault() ?? Array.Empty<string>()))
                .Build();

            var id = ProcessPostRequest<MediaBrowserCreated>(request).Id;

            foreach (var rest in chunks.Skip(1))
            {
                AddToCollection(settings, id, rest);
            }

            return id;
        }

        public virtual void AddToCollection(MediaBrowserSettings settings, string collectionId, IEnumerable<string> itemIds)
        {
            foreach (var chunk in itemIds.Chunk(IdChunkSize))
            {
                var request = BuildRequest($"/Collections/{collectionId}/Items", settings)
                    .Post()
                    .AddQueryParam("ids", string.Join(",", chunk))
                    .Build();

                ProcessRequest(request);
            }
        }

        public virtual void RemoveFromCollection(MediaBrowserSettings settings, string collectionId, IEnumerable<string> itemIds)
        {
            foreach (var chunk in itemIds.Chunk(IdChunkSize))
            {
                var request = BuildRequest($"/Collections/{collectionId}/Items", settings)
                    .AddQueryParam("ids", string.Join(",", chunk))
                    .Build();

                ProcessDeleteRequest(request);
            }
        }

        public virtual string CreatePlaylist(MediaBrowserSettings settings, string name, IEnumerable<string> itemIds)
        {
            var request = BuildRequest("/Playlists", settings).Post().Build();
            request.Headers.ContentType = "application/json";
            request.SetContent(new
            {
                Name = name,
                Ids = itemIds.ToArray(),
                settings.UserId,
                MediaType = "Video"
            }.ToJson());

            return ProcessPostRequest<MediaBrowserCreated>(request).Id;
        }

        public virtual List<MediaBrowserPlaylistItem> GetPlaylistItems(MediaBrowserSettings settings, string playlistId)
        {
            var request = BuildRequest($"/Playlists/{playlistId}/Items", settings)
                .AddQueryParam("userId", settings.UserId)
                .Build();

            return ProcessGetRequest<MediaBrowserPlaylistItems>(request).Items ?? new List<MediaBrowserPlaylistItem>();
        }

        public virtual void AddToPlaylist(MediaBrowserSettings settings, string playlistId, IEnumerable<string> itemIds)
        {
            foreach (var chunk in itemIds.Chunk(IdChunkSize))
            {
                var request = BuildRequest($"/Playlists/{playlistId}/Items", settings)
                    .Post()
                    .AddQueryParam("ids", string.Join(",", chunk))
                    .AddQueryParam("userId", settings.UserId)
                    .Build();

                ProcessRequest(request);
            }
        }

        public virtual void RemoveFromPlaylist(MediaBrowserSettings settings, string playlistId, IEnumerable<string> playlistItemIds)
        {
            foreach (var chunk in playlistItemIds.Chunk(IdChunkSize))
            {
                var request = BuildRequest($"/Playlists/{playlistId}/Items", settings)
                    .AddQueryParam("entryIds", string.Join(",", chunk))
                    .Build();

                ProcessDeleteRequest(request);
            }
        }

        public virtual void DeleteItem(MediaBrowserSettings settings, string itemId)
        {
            var request = BuildRequest($"/Items/{itemId}", settings).Build();

            ProcessDeleteRequest(request);
        }

        // Jellyfin 10.9+ accepts the Authorization header; old Emby only knows X-Emby-Token, so retry once with it on 401.
        private T ProcessGetRequest<T>(HttpRequest request)
            where T : new()
        {
            var response = SendWithTokenFallback(request, r => _httpClient.Get<T>(r));
            _logger.Trace("Response: {0}", response.Content);

            CheckForError(response);

            return response.Resource;
        }

        private string ProcessRequest(HttpRequest request)
        {
            var response = SendWithTokenFallback(request, _httpClient.Post);
            _logger.Trace("Response: {0}", response.Content);

            CheckForError(response);

            return response.Content;
        }

        private T ProcessPostRequest<T>(HttpRequest request)
            where T : new()
        {
            var response = SendWithTokenFallback(request, r => _httpClient.Post<T>(r));
            _logger.Trace("Response: {0}", response.Content);

            return response.Resource;
        }

        private void ProcessDeleteRequest(HttpRequest request)
        {
            request.Method = HttpMethod.Delete;
            var response = SendWithTokenFallback(request, _httpClient.Execute);
            _logger.Trace("Response: {0}", response.Content);
        }

        private static TResponse SendWithTokenFallback<TResponse>(HttpRequest request, Func<HttpRequest, TResponse> send)
            where TResponse : HttpResponse
        {
            request.RateLimit = TimeSpan.FromMilliseconds(250);
            request.RateLimitKey = $"jellyfin-{request.Url.Host}";

            // The first 401 is expected on servers that only know X-Emby-Token; don't log it as an error.
            var suppressed = request.SuppressHttpErrorStatusCodes;
            request.SuppressHttpErrorStatusCodes = (suppressed ?? Enumerable.Empty<HttpStatusCode>()).Append(HttpStatusCode.Unauthorized).ToList();

            var response = send(request);

            if (response.StatusCode != HttpStatusCode.Unauthorized)
            {
                return response;
            }

            var token = request.Headers["X-MediaBrowser-Token"];
            request.Headers.Remove("Authorization");
            request.Headers.Remove("X-MediaBrowser-Token");
            request.Headers.Add("X-Emby-Token", token);
            request.SuppressHttpErrorStatusCodes = suppressed;

            return send(request);
        }

        private string GetUrl(MediaBrowserSettings settings)
        {
            var scheme = settings.UseSsl ? "https" : "http";
            return $@"{scheme}://{settings.Address}";
        }

        private HttpRequestBuilder BuildRequest(string path, MediaBrowserSettings settings)
        {
            var url = GetUrl(settings);
            var request = new HttpRequestBuilder(url).Resource(path);

            request.Headers.Add("X-MediaBrowser-Token", settings.ApiKey);
            request.Headers.Add("Authorization", $"MediaBrowser Token=\"{settings.ApiKey}\"");

            return request;
        }

        private void CheckForError(HttpResponse response)
        {
            _logger.Debug("Looking for error in response: {0}", response);

            // TODO: actually check for the error
        }
    }
}
