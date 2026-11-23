using FluentMigrator;
using NzbDrone.Core.Datastore.Migration.Framework;

namespace NzbDrone.Core.Datastore.Migration
{
    [Migration(245)]
    public class episode_available_at : NzbDroneMigrationBase
    {
        protected override void MainDbUpgrade()
        {
            Alter.Table("Episodes").AddColumn("AvailableAtUtc").AsDateTimeOffset().Nullable();

            // Rows that predate the column: stream time (if known) or the broadcast time; the delay and dub rules apply on the next refresh.
            Execute.Sql("UPDATE \"Episodes\" SET \"AvailableAtUtc\" = COALESCE(\"StreamAirDateUtc\", \"AirDateUtc\")");

            Create.Index().OnTable("Episodes").OnColumn("AvailableAtUtc");
        }
    }
}
