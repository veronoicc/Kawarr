using FluentMigrator;
using NzbDrone.Core.Datastore.Migration.Framework;

namespace NzbDrone.Core.Datastore.Migration
{
    [Migration(247)]
    public class kawarr_naming : NzbDroneMigrationBase
    {
        protected override void MainDbUpgrade()
        {
            // Kawarr databases are created fresh: the three TV-era formats are dropped, not converted.
            Delete.Column("StandardEpisodeFormat").FromTable("NamingConfig");
            Delete.Column("DailyEpisodeFormat").FromTable("NamingConfig");
            Delete.Column("AnimeEpisodeFormat").FromTable("NamingConfig");

            Alter.Table("NamingConfig")
                .AddColumn("EpisodeFormat").AsString().NotNullable().WithDefaultValue("{Franchise Title} - S{Output Season:00}E{Output Episode:00} - {Episode Title} {[Quality Full]}{[Audio Info]}{[Release Group]}")
                .AddColumn("FranchiseFolderFormat").AsString().NotNullable().WithDefaultValue("{Franchise Title}")
                .AddColumn("EntryFolderFormat").AsString().NotNullable().WithDefaultValue("{Entry Title} [anidb-{AniDB Id}]")
                .AddColumn("UnmappedFolderFormat").AsString().NotNullable().WithDefaultValue("{Entry Title}")
                .AddColumn("MovieFormat").AsString().NotNullable().WithDefaultValue("{Entry Title} ({Year})")
                .AddColumn("FolderGrouping").AsInt32().NotNullable().WithDefaultValue(0)
                .AddColumn("OutputNumbering").AsInt32().NotNullable().WithDefaultValue(0)
                .AddColumn("MovieRootFolder").AsString().NotNullable().WithDefaultValue(string.Empty)
                .AddColumn("MovieLayout").AsInt32().NotNullable().WithDefaultValue(0);

            Update.Table("NamingConfig").Set(new { SeasonFolderFormat = "Season {Output Season:00}" }).AllRows();
        }
    }
}
