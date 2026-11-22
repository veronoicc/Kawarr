using System.Collections.Generic;
using NzbDrone.Core.Datastore;
using NzbDrone.Core.Messaging.Events;

namespace NzbDrone.Core.Tv
{
    public interface IArcRepository : IBasicRepository<Arc>
    {
        List<Arc> FindBySeriesId(int seriesId);
    }

    public class ArcRepository : BasicRepository<Arc>, IArcRepository
    {
        public ArcRepository(IMainDatabase database, IEventAggregator eventAggregator)
            : base(database, eventAggregator)
        {
        }

        public List<Arc> FindBySeriesId(int seriesId)
        {
            return Query(x => x.SeriesId == seriesId);
        }
    }
}
