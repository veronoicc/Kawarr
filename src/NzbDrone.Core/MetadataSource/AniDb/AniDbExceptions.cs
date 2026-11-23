using System;
using NzbDrone.Common.Exceptions;

namespace NzbDrone.Core.MetadataSource.AniDb
{
    public class AniDbException : NzbDroneException
    {
        public AniDbException(string message)
            : base(message)
        {
        }

        public AniDbException(string message, Exception innerException)
            : base(message, innerException)
        {
        }
    }

    public class AniDbBannedException : AniDbException
    {
        public DateTime BannedUntil { get; }

        public AniDbBannedException(DateTime bannedUntil)
            : base($"AniDB banned this client until {bannedUntil:u}")
        {
            BannedUntil = bannedUntil;
        }
    }

    public class AniDbClientException : AniDbException
    {
        public AniDbClientException()
            : base("AniDB rejected the client name or version (client not registered)")
        {
        }
    }

    public class AniDbNotConfiguredException : AniDbException
    {
        public AniDbNotConfiguredException()
            : base("AniDB username and password are required to identify files (Settings > Metadata Sources)")
        {
        }
    }
}
