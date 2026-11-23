using System.Linq;
using Dapper;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Datastore.Migration;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.Datastore.Migration
{
    [TestFixture]
    public class watch_order_is_defaultFixture : MigrationTest<watch_order_is_default>
    {
        [Test]
        public void should_add_is_default_defaulting_to_false()
        {
            var db = WithDapperMigrationTestDb(c => { });

            db.Execute("INSERT INTO \"WatchOrders\" (\"FranchiseId\", \"Name\", \"Kind\", \"IsRoute\", \"UpdatedAt\") VALUES (1, 'Release order', 0, FALSE, '2026-01-01T00:00:00Z')");

            db.Query<bool>("SELECT \"IsDefault\" FROM \"WatchOrders\"").Single().Should().BeFalse();
        }
    }
}
