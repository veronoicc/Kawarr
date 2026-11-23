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
    public class remove_series_folder_formatFixture : MigrationTest<remove_series_folder_format>
    {
        [Test]
        public void should_drop_series_folder_format_and_keep_the_kawarr_folder_formats()
        {
            var db = WithDapperMigrationTestDb(c =>
            {
                c.Insert.IntoTable("NamingConfig").Row(new
                {
                    RenameEpisodes = true,
                    ReplaceIllegalCharacters = true,
                    ColonReplacementFormat = 0,
                    CustomColonReplacementFormat = string.Empty,
                    MultiEpisodeStyle = 0,
                    SeriesFolderFormat = "{Series Title}",
                    SeasonFolderFormat = "Season {Output Season:00}",
                    SpecialsFolderFormat = "Specials"
                });
            });

            var folder = db.Query<string>("SELECT \"FranchiseFolderFormat\" FROM \"NamingConfig\"").Single();

            folder.Should().Be("{Franchise Title}");

            var query = () => db.Query<string>("SELECT \"SeriesFolderFormat\" FROM \"NamingConfig\"").ToList();

            query.Should().Throw<Exception>();
        }
    }
}
