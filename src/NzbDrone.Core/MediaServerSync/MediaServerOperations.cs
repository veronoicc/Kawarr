using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using NzbDrone.Common.Disk;
using NzbDrone.Common.Extensions;
using NzbDrone.Common.Http;
using NzbDrone.Core.Notifications.Emby;
using NzbDrone.Core.Notifications.Plex;
using NzbDrone.Core.Notifications.Plex.Server;

namespace NzbDrone.Core.MediaServerSync
{
    // What differs per media server. The lifecycle (hashing, state rows, orphan sweep, recreate) lives in MediaServerSyncService.
    // Item ids are whatever the server uses to address a library item (Jellyfin item id, Plex rating key).
    internal interface IMediaServerOperations
    {
        bool SyncCollections { get; }
        bool SyncWatchOrderPlaylists { get; }

        // Loads the library lookups now, so an unreachable server fails once per connection instead of once per franchise.
        void Prepare();

        // Item of a series folder (show)
        string FolderId(string path);

        // Item of a single media file (episode or movie)
        string FileId(string path);

        // Item of a media file that can be put in a collection when its show is not there (movies)
        string CollectableFileId(string path);

        // A franchise gets one collection per slot: Plex collections cannot span libraries, so the slot is minus the section id there; 0 on Jellyfin.
        int CollectionSlot(string id);

        string CreateCollection(int slot, string name, List<string> ids);
        string CreatePlaylist(string name, List<string> ids);
        void UpdateCollection(string remoteId, List<string> added, List<string> removed);

        // Returns the id of the up-to-date playlist, or null when it was deleted and must be created again.
        string UpdatePlaylist(string remoteId, string name, List<string> ids);
        void Delete(MediaServerSyncKind kind, string remoteId);

        // The remote object does not exist (any more).
        bool IsGone(Exception ex);
    }

    internal class JellyfinOperations : IMediaServerOperations
    {
        private readonly MediaBrowserProxy _proxy;
        private readonly MediaBrowserSettings _settings;
        private readonly Lazy<Dictionary<string, string>> _idByPath;

        public JellyfinOperations(MediaBrowserProxy proxy, MediaBrowserSettings settings)
        {
            _proxy = proxy;
            _settings = settings;
            _idByPath = new Lazy<Dictionary<string, string>>(() =>
            {
                var idByPath = new Dictionary<string, string>(StringComparer.Ordinal);

                foreach (var item in proxy.GetLibraryItems(settings))
                {
                    if (item.Path.IsNotNullOrWhiteSpace() && item.Id.IsNotNullOrWhiteSpace())
                    {
                        idByPath.TryAdd(item.Path, item.Id);
                    }
                }

                return idByPath;
            });
        }

        public bool SyncCollections => _settings.SyncCollections;
        public bool SyncWatchOrderPlaylists => _settings.SyncWatchOrderPlaylists;

        public void Prepare() => _ = _idByPath.Value;

        public string FolderId(string path) => FileId(path);

        public string FileId(string path)
        {
            return _idByPath.Value.GetValueOrDefault(MediaBrowserService.MapPath(_settings, path));
        }

        public string CollectableFileId(string path) => FileId(path);

        public int CollectionSlot(string id) => 0;

        public string CreateCollection(int slot, string name, List<string> ids) => _proxy.CreateCollection(_settings, name, ids);

        public string CreatePlaylist(string name, List<string> ids) => _proxy.CreatePlaylist(_settings, name, ids);

        public void UpdateCollection(string remoteId, List<string> added, List<string> removed)
        {
            if (added.Any())
            {
                _proxy.AddToCollection(_settings, remoteId, added);
            }

            if (removed.Any())
            {
                _proxy.RemoveFromCollection(_settings, remoteId, removed);
            }
        }

        // The playlist Move endpoint rejects API-key auth, so only appends are done in place; any other order change recreates it.
        public string UpdatePlaylist(string remoteId, string name, List<string> ids)
        {
            var current = _proxy.GetPlaylistItems(_settings, remoteId).Select(c => c.Id).ToList();

            if (ids.Count >= current.Count && ids.Take(current.Count).SequenceEqual(current))
            {
                var tail = ids.Skip(current.Count).ToList();

                if (tail.Any())
                {
                    _proxy.AddToPlaylist(_settings, remoteId, tail);
                }

                return remoteId;
            }

            _proxy.DeleteItem(_settings, remoteId);

            return null;
        }

        public void Delete(MediaServerSyncKind kind, string remoteId) => _proxy.DeleteItem(_settings, remoteId);

        // Jellyfin answers 404, or 400 for ids it cannot resolve, once the collection/playlist was deleted on the server.
        public bool IsGone(Exception ex)
        {
            return ex is HttpException { Response.StatusCode: HttpStatusCode.NotFound or HttpStatusCode.BadRequest };
        }
    }

    internal class PlexOperations : IMediaServerOperations
    {
        private const int ShowType = 2;
        private const int MovieType = 1;
        private const int EpisodeType = 4;

        private readonly IPlexServerProxy _proxy;
        private readonly PlexServerSettings _settings;
        private readonly Lazy<string> _machineId;
        private readonly Lazy<List<Section>> _sections;
        private readonly Dictionary<string, int> _sectionOfKey = new(StringComparer.Ordinal);

        public PlexOperations(IPlexServerProxy proxy, PlexServerSettings settings)
        {
            _proxy = proxy;
            _settings = settings;
            _machineId = new Lazy<string>(() => proxy.GetMachineIdentifier(settings));

            // Item lists of a section are only fetched once a franchise path falls under one of its locations.
            _sections = new Lazy<List<Section>>(() => proxy.GetSections(settings).Select(s => new Section(s,
                new Lazy<Dictionary<string, string>>(() => Load(s, ShowType)),
                new Lazy<Dictionary<string, string>>(() => Load(s, s.Type == "movie" ? MovieType : EpisodeType)))).ToList());
        }

        public bool SyncCollections => _settings.SyncCollections;
        public bool SyncWatchOrderPlaylists => _settings.SyncWatchOrderPlaylists;

        public void Prepare()
        {
            _ = _machineId.Value;
            _ = _sections.Value;
        }

        public string FolderId(string path) => Find(path, s => s.Movie ? null : s.Folders.Value);

        public string FileId(string path) => Find(path, s => s.Files.Value);

        // Collections of a show library hold shows, those of a movie library hold movies.
        public string CollectableFileId(string path) => Find(path, s => s.Movie ? s.Files.Value : null);

        public int CollectionSlot(string id) => -_sectionOfKey[id];

        public string CreateCollection(int slot, string name, List<string> ids)
        {
            var section = _sections.Value.First(s => s.Plex.Id == -slot);

            return _proxy.CreateCollection(_settings, section.Plex.Id, section.Movie ? MovieType : ShowType, name, _machineId.Value, ids);
        }

        public string CreatePlaylist(string name, List<string> ids) => _proxy.CreatePlaylist(_settings, name, _machineId.Value, ids);

        public void UpdateCollection(string remoteId, List<string> added, List<string> removed)
        {
            if (added.Any())
            {
                _proxy.AddToCollection(_settings, remoteId, _machineId.Value, added);
            }

            if (removed.Any())
            {
                _proxy.RemoveFromCollection(_settings, remoteId, removed);
            }
        }

        public string UpdatePlaylist(string remoteId, string name, List<string> ids) => _proxy.ReplacePlaylist(_settings, remoteId, name, _machineId.Value, ids);

        public void Delete(MediaServerSyncKind kind, string remoteId)
        {
            if (kind == MediaServerSyncKind.Collection)
            {
                _proxy.DeleteCollection(_settings, remoteId);
            }
            else
            {
                _proxy.DeletePlaylist(_settings, remoteId);
            }
        }

        public bool IsGone(Exception ex) => ex is PlexNotFoundException;

        private string Find(string path, Func<Section, Dictionary<string, string>> pick)
        {
            var mapped = MediaBrowserService.MapPath(_settings.MapFrom, _settings.MapTo, path);
            var osPath = new OsPath(mapped);

            foreach (var section in _sections.Value.Where(s => s.Plex.Locations.Any(l => new OsPath(l.Path).Contains(osPath))))
            {
                if (pick(section)?.TryGetValue(mapped, out var id) == true)
                {
                    return id;
                }
            }

            return null;
        }

        // Rating keys by folder (shows) or by file (episodes, movies)
        private Dictionary<string, string> Load(PlexSection section, int type)
        {
            var idByPath = new Dictionary<string, string>(StringComparer.Ordinal);

            foreach (var item in _proxy.GetSectionItems(_settings, section.Id, type))
            {
                var paths = type == ShowType ? item.Locations.Select(l => l.Path) : item.Media.SelectMany(m => m.Parts).Select(p => p.File);

                if (item.Id.IsNullOrWhiteSpace())
                {
                    continue;
                }

                foreach (var path in paths.Where(p => p.IsNotNullOrWhiteSpace()))
                {
                    idByPath.TryAdd(path, item.Id);

                    if (type != EpisodeType)
                    {
                        _sectionOfKey[item.Id] = section.Id;
                    }
                }
            }

            return idByPath;
        }

        private class Section
        {
            public Section(PlexSection plex, Lazy<Dictionary<string, string>> folders, Lazy<Dictionary<string, string>> files)
            {
                Plex = plex;
                Folders = folders;
                Files = files;
            }

            public PlexSection Plex { get; }
            public Lazy<Dictionary<string, string>> Folders { get; }
            public Lazy<Dictionary<string, string>> Files { get; }
            public bool Movie => Plex.Type == "movie";
        }
    }
}
