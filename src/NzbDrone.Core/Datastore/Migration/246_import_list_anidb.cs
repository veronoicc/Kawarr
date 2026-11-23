using FluentMigrator;
using NzbDrone.Core.Datastore.Migration.Framework;

namespace NzbDrone.Core.Datastore.Migration
{
    [Migration(246)]
    public class import_list_anidb : NzbDroneMigrationBase
    {
        protected override void MainDbUpgrade()
        {
            // Rows were keyed by TVDB/TMDB/IMDb ids, which mean nothing for AniDB entries; list items are re-fetched on the
            // next list sync and exclusions start empty, so the tables are recreated keyed by AniDB id.
            Delete.Table("ImportListItems");
            Delete.Table("ImportListExclusions");

            Create.TableForModel("ImportListItems")
                .WithColumn("ImportListId").AsInt32()
                .WithColumn("Title").AsString()
                .WithColumn("AniDbId").AsInt32().NotNullable().WithDefaultValue(0)
                .WithColumn("Year").AsInt32().Nullable()
                .WithColumn("MalId").AsInt32().Nullable()
                .WithColumn("AniListId").AsInt32().Nullable()
                .WithColumn("ReleaseDate").AsDateTimeOffset().Nullable();

            Create.TableForModel("ImportListExclusions")
                .WithColumn("AniDbId").AsInt32().NotNullable().Unique()
                .WithColumn("Title").AsString().NotNullable();
        }
    }
}
