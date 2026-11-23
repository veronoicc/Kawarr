using System;
using NzbDrone.Common.Exceptions;

namespace NzbDrone.Core.Notifications.Plex
{
    public class PlexException : NzbDroneException
    {
        public PlexException(string message)
            : base(message)
        {
        }

        public PlexException(string message, params object[] args)
            : base(message, args)
        {
        }

        public PlexException(string message, Exception innerException)
            : base(message, innerException)
        {
        }
    }

    // Plex answered 404: the collection/playlist/item is not (or no longer) there.
    public class PlexNotFoundException : PlexException
    {
        public PlexNotFoundException(string message, params object[] args)
            : base(message, args)
        {
        }
    }
}
