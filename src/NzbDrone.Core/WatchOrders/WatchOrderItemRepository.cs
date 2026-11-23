using System.Collections.Generic;
using System.Data;
using System.Linq;
using Dapper;
using NzbDrone.Core.Datastore;
using NzbDrone.Core.Messaging.Events;

namespace NzbDrone.Core.WatchOrders
{
    public interface IWatchOrderItemRepository : IBasicRepository<WatchOrderItem>
    {
        List<WatchOrderItem> FindByOrderId(int orderId);
        List<WatchOrderItem> FindByOrderIds(List<int> orderIds);

        // Delete + insert in one transaction: a failure keeps the old items.
        void ReplaceItems(int orderId, IList<WatchOrderItem> items);
    }

    public class WatchOrderItemRepository : BasicRepository<WatchOrderItem>, IWatchOrderItemRepository
    {
        public WatchOrderItemRepository(IMainDatabase database, IEventAggregator eventAggregator)
            : base(database, eventAggregator)
        {
        }

        public List<WatchOrderItem> FindByOrderId(int orderId)
        {
            return Query(x => x.WatchOrderId == orderId).OrderBy(x => x.Position).ToList();
        }

        public List<WatchOrderItem> FindByOrderIds(List<int> orderIds)
        {
            return Query(x => orderIds.Contains(x.WatchOrderId)).OrderBy(x => x.WatchOrderId).ThenBy(x => x.Position).ToList();
        }

        public void ReplaceItems(int orderId, IList<WatchOrderItem> items)
        {
            using var conn = _database.OpenConnection();
            using var tran = conn.BeginTransaction(IsolationLevel.ReadCommitted);

            conn.Execute($"DELETE FROM \"{_table}\" WHERE \"WatchOrderId\" = @orderId", new { orderId }, tran);

            if (items.Any())
            {
                conn.Execute(
                    $"INSERT INTO \"{_table}\" (\"WatchOrderId\", \"Position\", \"AniDbId\", \"AniDbEpisodeNumber\", \"Note\") VALUES (@WatchOrderId, @Position, @AniDbId, @AniDbEpisodeNumber, @Note)",
                    items.ToList(),
                    tran);
            }

            tran.Commit();
        }
    }
}
