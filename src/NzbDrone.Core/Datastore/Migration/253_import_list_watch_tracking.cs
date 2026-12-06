using FluentMigrator;
using NzbDrone.Core.Datastore.Migration.Framework;

namespace NzbDrone.Core.Datastore.Migration
{
    [Migration(253)]
    public class import_list_watch_tracking : NzbDroneMigrationBase
    {
        protected override void MainDbUpgrade()
        {
            Alter.Table("ImportLists")
                 .AddColumn("AddFranchise").AsBoolean().NotNullable().WithDefaultValue(false)
                 .AddColumn("WatchedHandling").AsInt32().NotNullable().WithDefaultValue(0)
                 .AddColumn("WatchedDryRun").AsBoolean().NotNullable().WithDefaultValue(false)
                 .AddColumn("TreatDroppedAsWatched").AsBoolean().NotNullable().WithDefaultValue(false)
                 .AddColumn("EpisodesAhead").AsInt32().NotNullable().WithDefaultValue(0)
                 .AddColumn("WatchedDeleteGraceDays").AsInt32().NotNullable().WithDefaultValue(0);

            Alter.Table("ImportListItems")
                 .AddColumn("WatchedEpisodes").AsInt32().NotNullable().WithDefaultValue(0)
                 .AddColumn("EntryStatus").AsInt32().NotNullable().WithDefaultValue(0);

            Alter.Table("Episodes")
                 .AddColumn("WatchedAt").AsDateTimeOffset().Nullable();
        }
    }
}
