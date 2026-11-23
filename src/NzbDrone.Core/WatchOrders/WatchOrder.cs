using System;
using System.Collections.Generic;
using NzbDrone.Core.Datastore;

namespace NzbDrone.Core.WatchOrders
{
    public class WatchOrder : ModelBase
    {
        public WatchOrder()
        {
            Items = new List<WatchOrderItem>();
        }

        public int FranchiseId { get; set; }
        public string Name { get; set; }
        public WatchOrderKind Kind { get; set; }
        public bool IsRoute { get; set; }

        // Community orders only: the community data flagged it as the default; refreshed on every sync.
        public bool IsDefault { get; set; }
        public string SourceRef { get; set; }
        public DateTime UpdatedAt { get; set; }

        // Loaded by the service, ordered by position; not a column.
        public List<WatchOrderItem> Items { get; set; }
    }
}
