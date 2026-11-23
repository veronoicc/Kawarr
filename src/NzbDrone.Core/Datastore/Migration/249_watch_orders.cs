using FluentMigrator;
using NzbDrone.Core.Datastore.Migration.Framework;

namespace NzbDrone.Core.Datastore.Migration
{
    [Migration(249)]
    public class watch_orders : NzbDroneMigrationBase
    {
        protected override void MainDbUpgrade()
        {
            Create.TableForModel("WatchOrders")
                  .WithColumn("FranchiseId").AsInt32().NotNullable()
                  .WithColumn("Name").AsString().NotNullable()
                  .WithColumn("Kind").AsInt32().NotNullable()
                  .WithColumn("IsRoute").AsBoolean().NotNullable()
                  .WithColumn("SourceRef").AsString().Nullable()
                  .WithColumn("UpdatedAt").AsDateTimeOffset().NotNullable();

            Create.Index().OnTable("WatchOrders").OnColumn("FranchiseId");

            Create.TableForModel("WatchOrderItems")
                  .WithColumn("WatchOrderId").AsInt32().NotNullable()
                  .WithColumn("Position").AsInt32().NotNullable()
                  .WithColumn("AniDbId").AsInt32().NotNullable()
                  .WithColumn("AniDbEpisodeNumber").AsString().NotNullable()
                  .WithColumn("Note").AsString().Nullable();

            Create.Index().OnTable("WatchOrderItems").OnColumn("WatchOrderId").Ascending().OnColumn("Position").Ascending().WithOptions().Unique();
        }
    }
}
