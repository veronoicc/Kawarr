using NzbDrone.Common.Messaging;

namespace NzbDrone.Core.Tv.Events
{
    public class SeriesUpdatedEvent : IEvent
    {
        public Series Series { get; private set; }

        // True only when raised by a metadata refresh; other publishers (title re-derivation, AniDB removal) leave it false.
        public bool Refreshed { get; private set; }

        public SeriesUpdatedEvent(Series series, bool refreshed = false)
        {
            Series = series;
            Refreshed = refreshed;
        }
    }
}
