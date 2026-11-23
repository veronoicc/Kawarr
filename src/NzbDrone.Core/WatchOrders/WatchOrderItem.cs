using NzbDrone.Core.Datastore;

namespace NzbDrone.Core.WatchOrders
{
    // Points at an AniDB (aid, epno), not an episode row, so it survives entries being removed and re-added.
    public class WatchOrderItem : ModelBase
    {
        public int WatchOrderId { get; set; }
        public int Position { get; set; }
        public int AniDbId { get; set; }
        public string AniDbEpisodeNumber { get; set; }
        public string Note { get; set; }
    }
}
