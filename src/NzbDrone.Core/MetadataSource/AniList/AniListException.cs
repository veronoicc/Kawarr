using NzbDrone.Common.Exceptions;

namespace NzbDrone.Core.MetadataSource.AniList
{
    public class AniListException : NzbDroneException
    {
        public AniListException(string message)
            : base(message)
        {
        }
    }
}
