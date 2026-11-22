using System;
using System.Linq;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Datastore.Migration;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.Datastore.Migration
{
    [TestFixture]
    public class release_attributesFixture : MigrationTest<release_attributes>
    {
        [Test]
        public void should_default_release_attributes_of_existing_files_to_none()
        {
            var db = WithMigrationTestDb(c =>
            {
                c.Insert.IntoTable("EpisodeFiles").Row(new
                {
                    SeriesId = 1,
                    SeasonNumber = 1,
                    RelativePath = "Season 01/S01E05.mkv",
                    Size = 125.Megabytes(),
                    DateAdded = DateTime.UtcNow.AddDays(-5),
                    Quality = "{ \"quality\": 4, \"revision\": { \"version\": 1, \"real\": 0, \"isRepack\": false } }",
                    Languages = "[1]"
                });
            });

            var items = db.Query<EpisodeFile243>("SELECT \"ReleaseAttributes\" FROM \"EpisodeFiles\"");

            items.Should().HaveCount(1);
            items.First().ReleaseAttributes.Should().Be(0);
        }

        public class EpisodeFile243
        {
            public long ReleaseAttributes { get; set; }
        }
    }
}
