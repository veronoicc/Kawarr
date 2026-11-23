using FluentMigrator;
using NzbDrone.Core.Datastore.Migration.Framework;

namespace NzbDrone.Core.Datastore.Migration
{
    // Kawarr NFO is the default metadata consumer; the factory only inserts consumers that are missing, so this row stays as it is.
    [Migration(251)]
    public class default_metadata : NzbDroneMigrationBase
    {
        protected override void MainDbUpgrade()
        {
            Insert.IntoTable("Metadata").Row(new
            {
                Enable = true,
                Name = "Kawarr NFO (Jellyfin / Kodi)",
                Implementation = "KawarrNfoMetadata",
                Settings = "{\"seriesMetadata\":true,\"episodeMetadata\":true,\"movieMetadata\":true,\"seriesImages\":true,\"seasonImages\":true,\"episodeImages\":true}",
                ConfigContract = "KawarrNfoSettings"
            });
        }
    }
}
