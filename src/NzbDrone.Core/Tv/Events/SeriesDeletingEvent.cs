using System.Collections.Generic;
using NzbDrone.Common.Messaging;

namespace NzbDrone.Core.Tv.Events
{
    // Published synchronously before the series rows are deleted, SeriesDeletedEvent follows once they are gone.
    public class SeriesDeletingEvent : IEvent
    {
        public List<Series> Series { get; private set; }
        public bool DeleteFiles { get; private set; }

        public SeriesDeletingEvent(List<Series> series, bool deleteFiles)
        {
            Series = series;
            DeleteFiles = deleteFiles;
        }
    }
}
