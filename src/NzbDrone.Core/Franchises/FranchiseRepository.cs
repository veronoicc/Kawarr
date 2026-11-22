using System.Collections.Generic;
using System.Linq;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Datastore;
using NzbDrone.Core.Messaging.Events;
using NzbDrone.Core.Parser;

namespace NzbDrone.Core.Franchises
{
    public interface IFranchiseRepository : IBasicRepository<Franchise>
    {
        List<Franchise> FindByCleanTitle(string cleanTitle);
    }

    public class FranchiseRepository : BasicRepository<Franchise>, IFranchiseRepository
    {
        public FranchiseRepository(IMainDatabase database, IEventAggregator eventAggregator)
            : base(database, eventAggregator)
        {
        }

        public List<Franchise> FindByCleanTitle(string cleanTitle)
        {
            // ponytail: franchises are few; compare in memory because CleanSeriesTitle has no SQL equivalent
            return All().Where(f => f.Title.IsNotNullOrWhiteSpace() && f.Title.CleanSeriesTitle() == cleanTitle).ToList();
        }
    }
}
