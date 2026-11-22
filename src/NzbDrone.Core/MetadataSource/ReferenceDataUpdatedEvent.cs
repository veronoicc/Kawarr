using NzbDrone.Common.Messaging;

namespace NzbDrone.Core.MetadataSource
{
    // Published after every reference-data update attempt (success or failure) and when an AniDB ban is recorded.
    public class ReferenceDataUpdatedEvent : IEvent
    {
    }
}
