using System;
using Dapper;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Datastore.Migration;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.Datastore.Migration
{
    [TestFixture]
    public class import_list_anidbFixture : MigrationTest<import_list_anidb>
    {
        [Test]
        public void should_key_exclusions_and_items_by_anidb_id_and_drop_tvdb_keyed_rows()
        {
            var db = WithDapperMigrationTestDb(c =>
            {
                c.Insert.IntoTable("ImportListExclusions").Row(new { TvdbId = 81189, Title = "Old exclusion" });
                c.Insert.IntoTable("ImportListItems").Row(new { ImportListId = 1, Title = "Old item", TvdbId = 81189 });
            });

            db.Query<Row246>("SELECT \"Id\" FROM \"ImportListExclusions\"").Should().BeEmpty();
            db.Query<Row246>("SELECT \"Id\" FROM \"ImportListItems\"").Should().BeEmpty();

            db.Execute("INSERT INTO \"ImportListExclusions\" (\"AniDbId\", \"Title\") VALUES (9541, 'Attack on Titan')");
            db.Execute("INSERT INTO \"ImportListItems\" (\"ImportListId\", \"Title\", \"AniDbId\", \"MalId\", \"AniListId\") VALUES (1, 'Attack on Titan', 9541, 16498, 16498)");

            db.Query<Row246>("SELECT \"Id\" FROM \"ImportListExclusions\" WHERE \"AniDbId\" = 9541").Should().ContainSingle();
            db.Query<Row246>("SELECT \"Id\" FROM \"ImportListItems\" WHERE \"AniDbId\" = 9541").Should().ContainSingle();

            var duplicate = () => db.Execute("INSERT INTO \"ImportListExclusions\" (\"AniDbId\", \"Title\") VALUES (9541, 'Again')");
            duplicate.Should().Throw<Exception>();
        }

        public class Row246
        {
            public int Id { get; set; }
        }
    }
}
