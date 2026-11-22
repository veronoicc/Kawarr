using FluentMigrator;
using NzbDrone.Core.Datastore.Migration.Framework;

namespace NzbDrone.Core.Datastore.Migration
{
    [Migration(244)]
    public class community_data : NzbDroneMigrationBase
    {
        protected override void MainDbUpgrade()
        {
            Create.TableForModel("CommunityData")
                .WithColumn("Key").AsString().NotNullable()
                .WithColumn("Json").AsString().NotNullable()
                .WithColumn("FetchedAt").AsDateTimeOffset().NotNullable();

            Create.Index().OnTable("CommunityData").OnColumn("Key").Ascending().WithOptions().Unique();
        }
    }
}
