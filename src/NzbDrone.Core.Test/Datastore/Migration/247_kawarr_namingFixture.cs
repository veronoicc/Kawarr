using System;
using System.Linq;
using Dapper;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Datastore.Migration;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.Datastore.Migration
{
    [TestFixture]
    public class kawarr_namingFixture : MigrationTest<kawarr_naming>
    {
        private static void InsertOldRow(FluentMigrator.Builders.Insert.IInsertDataSyntax insert)
        {
            insert.Row(new
            {
                RenameEpisodes = true,
                MultiEpisodeStyle = 0,
                StandardEpisodeFormat = "{Series Title} - S{season:00}E{episode:00}",
                DailyEpisodeFormat = "{Series Title} - {Air-Date}",
                AnimeEpisodeFormat = "{Series Title} - {absolute:000}",
                SeriesFolderFormat = "{Series Title}",
                SeasonFolderFormat = "Season {season}",
                SpecialsFolderFormat = "Specials"
            });
        }

        [Test]
        public void should_add_anime_formats_with_defaults()
        {
            var db = WithDapperMigrationTestDb(c => InsertOldRow(c.Insert.IntoTable("NamingConfig")));

            var row = db.Query<NamingRow>("SELECT * FROM \"NamingConfig\"").Single();

            row.EpisodeFormat.Should().Be("{Franchise Title} - S{Output Season:00}E{Output Episode:00} - {Episode Title} {[Quality Full]}{[Audio Info]}{[Release Group]}");
            row.FranchiseFolderFormat.Should().Be("{Franchise Title}");
            row.EntryFolderFormat.Should().Be("{Entry Title} [anidb-{AniDB Id}]");
            row.UnmappedFolderFormat.Should().Be("{Entry Title}");
            row.MovieFormat.Should().Be("{Entry Title} ({Year})");
            row.SeasonFolderFormat.Should().Be("Season {Output Season:00}");
            row.FolderGrouping.Should().Be(0);
            row.OutputNumbering.Should().Be(0);
            row.MovieLayout.Should().Be(0);
        }

        [Test]
        public void should_drop_standard_daily_and_anime_formats()
        {
            var db = WithDapperMigrationTestDb(c => InsertOldRow(c.Insert.IntoTable("NamingConfig")));

            var query = () => db.Query<NamingRow>("SELECT \"AnimeEpisodeFormat\" FROM \"NamingConfig\"").ToList();

            query.Should().Throw<Exception>();
        }

        public class NamingRow
        {
            public string EpisodeFormat { get; set; }
            public string FranchiseFolderFormat { get; set; }
            public string EntryFolderFormat { get; set; }
            public string UnmappedFolderFormat { get; set; }
            public string MovieFormat { get; set; }
            public string SeasonFolderFormat { get; set; }
            public int FolderGrouping { get; set; }
            public int OutputNumbering { get; set; }
            public int MovieLayout { get; set; }
        }
    }
}
