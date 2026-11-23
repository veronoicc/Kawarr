using FluentMigrator;
using NzbDrone.Core.Datastore.Migration.Framework;

namespace NzbDrone.Core.Datastore.Migration
{
    [Migration(252)]
    public class media_server_sync_state : NzbDroneMigrationBase
    {
        protected override void MainDbUpgrade()
        {
            Create.TableForModel("MediaServerSyncStates")
                  .WithColumn("NotificationId").AsInt32().NotNullable()
                  .WithColumn("Kind").AsInt32().NotNullable()
                  .WithColumn("FranchiseId").AsInt32().NotNullable()
                  .WithColumn("WatchOrderId").AsInt32().NotNullable()
                  .WithColumn("RemoteName").AsString().NotNullable()
                  .WithColumn("RemoteId").AsString().NotNullable()
                  .WithColumn("ContentHash").AsString().NotNullable()
                  .WithColumn("ItemIds").AsString().NotNullable()
                  .WithColumn("LastSyncedAt").AsDateTimeOffset().NotNullable();

            Create.Index().OnTable("MediaServerSyncStates")
                  .OnColumn("NotificationId").Ascending()
                  .OnColumn("Kind").Ascending()
                  .OnColumn("FranchiseId").Ascending()
                  .OnColumn("WatchOrderId").Ascending()
                  .WithOptions().Unique();
        }
    }
}
