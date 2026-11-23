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

            var response = _httpClient.Get(request);
            _logger.Trace("Response: {0}", response.Content);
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
                               ImageUrl = "https://raw.githubusercontent.com/veronoicc/kawarr/main/Logo/64.png"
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
                .Build();

            return ProcessGetRequest<MediaBrowserItems>(request).Items ?? new List<MediaBrowserItem>();
        }

        public virtual string CreateCollection(MediaBrowserSettings settings, string name, IEnumerable<string> itemIds)
        {
            var request = BuildRequest("/Collections", settings)
                .Post()
                .AddQueryParam("name", name)
                .AddQueryParam("ids", string.Join(",", itemIds))
                .Build();

            return ProcessPostRequest<MediaBrowserCreated>(request).Id;
        }

        public virtual void AddToCollection(MediaBrowserSettings settings, string collectionId, IEnumerable<string> itemIds)
        {
            var request = BuildRequest($"/Collections/{collectionId}/Items", settings)
                .Post()
                .AddQueryParam("ids", string.Join(",", itemIds))
                .Build();

            ProcessRequest(request);
        }

        public virtual void RemoveFromCollection(MediaBrowserSettings settings, string collectionId, IEnumerable<string> itemIds)
        {
            var request = BuildRequest($"/Collections/{collectionId}/Items", settings)
                .AddQueryParam("ids", string.Join(",", itemIds))
                .Build();

            ProcessDeleteRequest(request);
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
            var request = BuildRequest($"/Playlists/{playlistId}/Items", settings)
                .Post()
                .AddQueryParam("ids", string.Join(",", itemIds))
                .AddQueryParam("userId", settings.UserId)
                .Build();

            ProcessRequest(request);
        }

        public virtual void RemoveFromPlaylist(MediaBrowserSettings settings, string playlistId, IEnumerable<string> playlistItemIds)
        {
            var request = BuildRequest($"/Playlists/{playlistId}/Items", settings)
                .AddQueryParam("entryIds", string.Join(",", playlistItemIds))
                .Build();

            ProcessDeleteRequest(request);
        }

        public virtual void MovePlaylistItem(MediaBrowserSettings settings, string playlistId, string playlistItemId, int index)
        {
            var request = BuildRequest($"/Playlists/{playlistId}/Items/{playlistItemId}/Move/{index}", settings)
                .Post()
                .Build();

            ProcessRequest(request);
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
        {
            try
            {
                return send(request);
            }
            catch (HttpException ex) when (ex.Response.StatusCode == HttpStatusCode.Unauthorized)
            {
                var token = request.Headers["X-MediaBrowser-Token"];
                request.Headers.Remove("Authorization");
                request.Headers.Remove("X-MediaBrowser-Token");
                request.Headers.Add("X-Emby-Token", token);

                return send(request);
            }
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
