using FluentMigrator;
using NzbDrone.Core.Datastore.Migration.Framework;

namespace NzbDrone.Core.Datastore.Migration
{
    [Migration(250)]
    public class watch_order_is_default : NzbDroneMigrationBase
    {
        protected override void MainDbUpgrade()
        {
            Alter.Table("WatchOrders").AddColumn("IsDefault").AsBoolean().NotNullable().WithDefaultValue(false);
        }
    }
}
