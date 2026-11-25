using System;
using System.Linq;
using Dapper;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Datastore.Migration;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.Datastore.Migration
{
    [TestFixture]
    public class watch_ordersFixture : MigrationTest<watch_orders>
    {
        [Test]
        public void should_create_tables_and_reject_a_duplicate_position()
        {
            var db = WithDapperMigrationTestDb(c => { });

            db.Execute("INSERT INTO \"WatchOrders\" (\"FranchiseId\", \"Name\", \"Kind\", \"IsRoute\", \"UpdatedAt\") VALUES (1, 'Release order', 0, FALSE, '2026-01-01T00:00:00Z')");
            db.Execute("INSERT INTO \"WatchOrderItems\" (\"WatchOrderId\", \"Position\", \"AniDbId\", \"AniDbEpisodeNumber\") VALUES (1, 0, 9541, '1')");

            db.Query<int>("SELECT COUNT(*) FROM \"WatchOrders\"").Single().Should().Be(1);

            var duplicate = () => db.Execute("INSERT INTO \"WatchOrderItems\" (\"WatchOrderId\", \"Position\", \"AniDbId\", \"AniDbEpisodeNumber\") VALUES (1, 0, 9541, '2')");

            duplicate.Should().Throw<Exception>();
        }
    }
}
