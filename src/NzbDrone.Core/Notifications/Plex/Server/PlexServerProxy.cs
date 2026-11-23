using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using NLog;
using NzbDrone.Common.EnvironmentInfo;
using NzbDrone.Common.Extensions;
using NzbDrone.Common.Http;
using NzbDrone.Common.Serializer;
using NzbDrone.Core.Configuration;

namespace NzbDrone.Core.Notifications.Plex.Server
{
    public interface IPlexServerProxy
    {
        List<PlexSection> GetTvSections(PlexServerSettings settings);
        List<PlexSection> GetSections(PlexServerSettings settings);
        string Version(PlexServerSettings settings);
        void Update(int sectionId, string path, PlexServerSettings settings);
        string GetMachineIdentifier(PlexServerSettings settings);
        List<PlexSectionItem> GetSectionItems(PlexServerSettings settings, int sectionId, int type);
        List<PlexSectionItem> GetPlayedItems(PlexServerSettings settings, int sectionId, int type, DateTime? since);
        string CreateCollection(PlexServerSettings settings, int sectionId, int type, string title, string machineId, IEnumerable<string> ratingKeys);
        void AddToCollection(PlexServerSettings settings, string collectionId, string machineId, IEnumerable<string> ratingKeys);
        void RemoveFromCollection(PlexServerSettings settings, string collectionId, IEnumerable<string> ratingKeys);
        void DeleteCollection(PlexServerSettings settings, string collectionId);
        string CreatePlaylist(PlexServerSettings settings, string title, string machineId, IEnumerable<string> ratingKeys);
        string ReplacePlaylist(PlexServerSettings settings, string playlistId, string title, string machineId, IEnumerable<string> ratingKeys);
        void DeletePlaylist(PlexServerSettings settings, string playlistId);
    }

    public class PlexServerProxy : IPlexServerProxy
    {
        private const int IdChunkSize = 50;

        private readonly IHttpClient _httpClient;
        private readonly IConfigService _configService;
        private readonly Logger _logger;

        public PlexServerProxy(IHttpClient httpClient, IConfigService configService, Logger logger)
        {
            _httpClient = httpClient;
            _configService = configService;
            _logger = logger;
        }

        public List<PlexSection> GetTvSections(PlexServerSettings settings)
        {
            return GetSections(settings).Where(d => d.Type == "show").ToList();
        }

        // Show and movie libraries; the only ones that can hold anime.
        public List<PlexSection> GetSections(PlexServerSettings settings)
        {
            var request = BuildRequest("library/sections", HttpMethod.Get, settings);
            var response = ProcessRequest(request, true);

            CheckForError(response);

            if (response.Contains("_children"))
            {
                return Json.Deserialize<PlexMediaContainerLegacy>(response)
                    .Sections
                    .Where(d => d.Type is "show" or "movie")
                    .Select(s => new PlexSection
                                 {
                                     Id = s.Id,
                                     Language = s.Language,
                                     Locations = s.Locations,
                                     Type = s.Type
                                 })
                    .ToList();
            }

            return Json.Deserialize<PlexResponse<PlexSectionsContainer>>(response)
                       .MediaContainer
                       .Sections
                       .Where(d => d.Type is "show" or "movie")
                       .ToList();
        }

        public void Update(int sectionId, string path, PlexServerSettings settings)
        {
            var resource = $"library/sections/{sectionId}/refresh";
            var request = BuildRequest(resource, HttpMethod.Get, settings);

            request.AddQueryParam("path", path);

            var response = ProcessRequest(request);

            CheckForError(response);
        }

        public string Version(PlexServerSettings settings)
        {
            var request = BuildRequest("identity", HttpMethod.Get, settings);
            var response = ProcessRequest(request);

            CheckForError(response);

            if (response.Contains("_children"))
            {
                return Json.Deserialize<PlexIdentity>(response)
                           .Version;
            }

            return Json.Deserialize<PlexResponse<PlexIdentity>>(response)
                       .MediaContainer
                       .Version;
        }

        public string GetMachineIdentifier(PlexServerSettings settings)
        {
            var response = ProcessRequest(BuildRequest("identity", HttpMethod.Get, settings), true);

            CheckForError(response);

            return Json.Deserialize<PlexResponse<PlexIdentity>>(response).MediaContainer.MachineIdentifier;
        }

        // type: 1 movie, 2 show, 4 episode
        public List<PlexSectionItem> GetSectionItems(PlexServerSettings settings, int sectionId, int type)
        {
            var request = BuildRequest($"library/sections/{sectionId}/all", HttpMethod.Get, settings);

            request.AddQueryParam("type", type);

            var response = ProcessRequest(request, true);

            CheckForError(response);

            return Json.Deserialize<PlexResponse<PlexSectionResponse>>(response).MediaContainer.Items;
        }

        // Items of a section that were played at least once, and since `since` when given. Plex reads a trailing ">" on the key as ">=".
        public List<PlexSectionItem> GetPlayedItems(PlexServerSettings settings, int sectionId, int type, DateTime? since)
        {
            var request = BuildRequest($"library/sections/{sectionId}/all", HttpMethod.Get, settings);

            request.AddQueryParam("type", type);
            request.AddQueryParam("viewCount>", 1);

            if (since.HasValue)
            {
                request.AddQueryParam("lastViewedAt>", new DateTimeOffset(since.Value.ToUniversalTime()).ToUnixTimeSeconds());
            }

            var response = ProcessRequest(request, true);

            CheckForError(response);

            return Json.Deserialize<PlexResponse<PlexSectionResponse>>(response).MediaContainer.Items;
        }

        public string CreateCollection(PlexServerSettings settings, int sectionId, int type, string title, string machineId, IEnumerable<string> ratingKeys)
        {
            var chunks = ratingKeys.Chunk(IdChunkSize).ToList();
            var request = BuildRequest("library/collections", HttpMethod.Post, settings);

            request.AddQueryParam("type", type);
            request.AddQueryParam("title", title);
            request.AddQueryParam("smart", 0);
            request.AddQueryParam("sectionId", sectionId);
            request.AddQueryParam("uri", BuildUri(machineId, chunks.FirstOrDefault() ?? Array.Empty<string>()));

            var id = ParseCreatedId(ProcessRequest(request, true));

            AddToCollection(settings, id, machineId, chunks.Skip(1).SelectMany(c => c));

            return id;
        }

        public void AddToCollection(PlexServerSettings settings, string collectionId, string machineId, IEnumerable<string> ratingKeys)
        {
            foreach (var chunk in ratingKeys.Chunk(IdChunkSize))
            {
                var request = BuildRequest($"library/collections/{collectionId}/items", HttpMethod.Put, settings);

                request.AddQueryParam("uri", BuildUri(machineId, chunk));

                CheckForError(ProcessRequest(request, true));
            }
        }

        public void RemoveFromCollection(PlexServerSettings settings, string collectionId, IEnumerable<string> ratingKeys)
        {
            foreach (var key in ratingKeys)
            {
                CheckForError(ProcessRequest(BuildRequest($"library/collections/{collectionId}/items/{key}", HttpMethod.Delete, settings), true));
            }
        }

        public void DeleteCollection(PlexServerSettings settings, string collectionId)
        {
            CheckForError(ProcessRequest(BuildRequest($"library/collections/{collectionId}", HttpMethod.Delete, settings), true));
        }

        public string CreatePlaylist(PlexServerSettings settings, string title, string machineId, IEnumerable<string> ratingKeys)
        {
            var chunks = ratingKeys.Chunk(IdChunkSize).ToList();
            var request = BuildRequest("playlists", HttpMethod.Post, settings);

            request.AddQueryParam("type", "video");
            request.AddQueryParam("title", title);
            request.AddQueryParam("smart", 0);
            request.AddQueryParam("uri", BuildUri(machineId, chunks.FirstOrDefault() ?? Array.Empty<string>()));

            var id = ParseCreatedId(ProcessRequest(request, true));

            foreach (var rest in chunks.Skip(1))
            {
                var add = BuildRequest($"playlists/{id}/items", HttpMethod.Put, settings);

                add.AddQueryParam("uri", BuildUri(machineId, rest));

                CheckForError(ProcessRequest(add, true));
            }

            return id;
        }

        // Playlist order cannot be edited reliably through the API: delete the old one and create it again.
        public string ReplacePlaylist(PlexServerSettings settings, string playlistId, string title, string machineId, IEnumerable<string> ratingKeys)
        {
            DeletePlaylist(settings, playlistId);

            return CreatePlaylist(settings, title, machineId, ratingKeys);
        }

        public void DeletePlaylist(PlexServerSettings settings, string playlistId)
        {
            try
            {
                CheckForError(ProcessRequest(BuildRequest($"playlists/{playlistId}", HttpMethod.Delete, settings), true));
            }
            catch (PlexNotFoundException)
            {
                // already gone
            }
        }

        private static string BuildUri(string machineId, IEnumerable<string> ratingKeys)
        {
            return $"server://{machineId}/com.plexapp.plugins.library/library/metadata/{string.Join(",", ratingKeys)}";
        }

        private static string ParseCreatedId(string response)
        {
            return Json.Deserialize<PlexResponse<PlexSectionResponse>>(response).MediaContainer.Items.First().Id;
        }

        private HttpRequestBuilder BuildRequest(string resource, HttpMethod method, PlexServerSettings settings)
        {
            var scheme = settings.UseSsl ? "https" : "http";

            var requestBuilder = new HttpRequestBuilder($"{scheme}://{settings.Host.ToUrlHost()}:{settings.Port}{settings.UrlBase}")
                                 .Accept(HttpAccept.Json)
                                 .AddQueryParam("X-Plex-Client-Identifier", _configService.PlexClientIdentifier)
                                 .AddQueryParam("X-Plex-Product", BuildInfo.AppName)
                                 .AddQueryParam("X-Plex-Platform", "Windows")
                                 .AddQueryParam("X-Plex-Platform-Version", "7")
                                 .AddQueryParam("X-Plex-Device-Name", BuildInfo.AppName)
                                 .AddQueryParam("X-Plex-Version", BuildInfo.Version.ToString());

            if (settings.AuthToken.IsNotNullOrWhiteSpace())
            {
                requestBuilder.AddQueryParam("X-Plex-Token", settings.AuthToken);
            }

            requestBuilder.ResourceUrl = resource;
            requestBuilder.Method = method;

            return requestBuilder;
        }

        private string ProcessRequest(HttpRequestBuilder requestBuilder, bool rateLimited = false)
        {
            var httpRequest = requestBuilder.Build();

            if (rateLimited)
            {
                httpRequest.RateLimit = TimeSpan.FromMilliseconds(250);
                httpRequest.RateLimitKey = $"plex-{httpRequest.Url.Host}";
            }

            HttpResponse response;

            _logger.Debug("Url: {0}", httpRequest.Url);

            try
            {
                response = _httpClient.Execute(httpRequest);
            }
            catch (HttpException ex)
            {
                if (ex.Response.StatusCode == HttpStatusCode.Unauthorized)
                {
                    throw new PlexAuthenticationException("Unauthorized - AuthToken is invalid");
                }

                if (ex.Response.StatusCode == HttpStatusCode.NotFound)
                {
                    throw new PlexNotFoundException("Plex Media Server answered 404 for {0}", httpRequest.Url.Path);
                }

                throw new PlexException("Unable to connect to Plex Media Server. Status Code: {0}", ex.Response.StatusCode);
            }
            catch (WebException ex)
            {
                if (ex.Status == WebExceptionStatus.TrustFailure)
                {
                    throw new PlexException("Unable to connect to Plex Media Server, certificate validation failed.", ex);
                }

                throw new PlexException($"Unable to connect to Plex Media Server, {ex.Message}", ex);
            }

            return response.Content;
        }

        private void CheckForError(string response)
        {
            _logger.Trace("Checking for error");

            if (response.IsNullOrWhiteSpace())
            {
                _logger.Trace("No response body returned, no error detected");
                return;
            }

            var error = response.Contains("_children") ?
                        Json.Deserialize<PlexError>(response) :
                        Json.Deserialize<PlexResponse<PlexError>>(response).MediaContainer;

            if (error != null && !error.Error.IsNullOrWhiteSpace())
            {
                throw new PlexException(error.Error);
            }

            _logger.Trace("No error detected");
        }
    }
}
