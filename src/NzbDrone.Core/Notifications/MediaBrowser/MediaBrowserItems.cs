using System;
using System.Collections.Generic;

namespace NzbDrone.Core.Notifications.Emby
{
    public class MediaBrowserItems
    {
        public List<MediaBrowserItem> Items { get; set; }
    }

    public class MediaBrowserItem
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Path { get; set; }

        public MediaBrowserProviderIds ProviderIds { get; set; }

        // Only filled when the request asked for user data.
        public MediaBrowserUserData UserData { get; set; }
    }

    public class MediaBrowserUserData
    {
        public bool Played { get; set; }
        public DateTime? LastPlayedDate { get; set; }
    }

    public class MediaBrowserCreated
    {
        public string Id { get; set; }
    }

    public class MediaBrowserPlaylistItems
    {
        public List<MediaBrowserPlaylistItem> Items { get; set; }
    }

    public class MediaBrowserPlaylistItem
    {
        // Item id and the id of its entry in the playlist (needed for remove/move).
        public string Id { get; set; }
        public string PlaylistItemId { get; set; }
    }

    public class MediaBrowserProviderIds
    {
        public string Imdb { get; set; }
        public int Tvdb { get; set; }
        public int Tmdb { get; set; }
    }

    public enum MediaBrowserMatchQuality
    {
        Id = 0,
        Name = 1,
        None = 2
    }
}
