using System;
using NzbDrone.Core.Datastore;

namespace NzbDrone.Core.MediaServerSync
{
    public enum MediaServerSyncKind
    {
        Collection = 0,
        Playlist = 1,

        // Not a remote object: LastSyncedAt is the play-state poll cursor of the connection (FranchiseId 0, no remote id).
        PlayStateCursor = 2
    }

    // What was last pushed to one media-server connection for one franchise (collection) or one watch order (playlist).
    public class MediaServerSyncState : ModelBase
    {
        public int NotificationId { get; set; }
        public MediaServerSyncKind Kind { get; set; }
        public int FranchiseId { get; set; }

        // Playlists: the watch order id. Collections: 0, or minus the library section id on Plex (one collection per library).
        public int WatchOrderId { get; set; }

        // Name the remote object was created with; a different name means recreate
        public string RemoteName { get; set; }
        public string RemoteId { get; set; }

        // SHA-256 of the ordered remote item ids; equal hash = nothing to push
        public string ContentHash { get; set; }

        // The ordered remote item ids, comma separated; diffed against the new ids to update collections
        public string ItemIds { get; set; }
        public DateTime LastSyncedAt { get; set; }
    }
}
