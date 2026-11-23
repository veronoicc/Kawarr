using FluentMigrator;
using NzbDrone.Core.Datastore.Migration.Framework;

namespace NzbDrone.Core.Datastore.Migration
{
    [Migration(248)]
    public class remove_series_folder_format : NzbDroneMigrationBase
    {
        protected override void MainDbUpgrade()
        {
            // Folders are built from FranchiseFolderFormat / EntryFolderFormat (per FolderGrouping) since 247.
            Delete.Column("SeriesFolderFormat").FromTable("NamingConfig");
        }
    }
}
