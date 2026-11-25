using System.Data;
using Dapper;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Datastore.Migration;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.Datastore.Migration;

[TestFixture]
public class kawarr_domainFixture : MigrationTest<kawarr_domain>
{
    [Test]
    public void should_create_franchise_and_relation_tables()
    {
        var db = WithDapperMigrationTestDb();

        db.Execute("INSERT INTO \"Franchises\" (\"Title\", \"RootAniDbId\") VALUES ('Attack on Titan', 9541)");
        db.Execute("INSERT INTO \"AnimeRelations\" (\"AniDbId\", \"RelatedAniDbId\", \"RelationType\", \"RawType\") VALUES (9541, 10944, 1, 'Sequel')");
        db.Execute("INSERT INTO \"Arcs\" (\"SeriesId\", \"Name\", \"Order\", \"StartEpisode\", \"EndEpisode\", \"Source\") VALUES (1, 'Arc 1', 1, 1, 10, 2)");

        db.QuerySingle<int>("SELECT COUNT(*) FROM \"Franchises\"").Should().Be(1);
        db.QuerySingle<int>("SELECT COUNT(*) FROM \"AnimeRelations\"").Should().Be(1);
        db.QuerySingle<int>("SELECT COUNT(*) FROM \"Arcs\"").Should().Be(1);
    }

    [Test]
    public void should_allow_two_series_with_same_tvdb_id()
    {
        var db = WithDapperMigrationTestDb();

        InsertSeries(db, aniDbId: 9541, tvdbId: 100);
        InsertSeries(db, aniDbId: 10944, tvdbId: 100);

        db.QuerySingle<int>("SELECT COUNT(*) FROM \"Series\" WHERE \"TvdbId\" = 100").Should().Be(2);
    }

    [Test]
    public void should_reject_duplicate_anidb_id()
    {
        var db = WithDapperMigrationTestDb();

        InsertSeries(db, aniDbId: 9541, tvdbId: 100);

        var ex = Assert.Catch(() => InsertSeries(db, aniDbId: 9541, tvdbId: 101));
        ex.Message.Should().Contain("AniDbId");
    }

    [Test]
    public void should_reject_duplicate_anidb_episode_id()
    {
        var db = WithDapperMigrationTestDb();

        InsertEpisode(db, 126577);

        var ex = Assert.Catch(() => InsertEpisode(db, 126577));
        ex.Message.Should().Contain("AniDbEpisodeId");
    }

    private static void InsertSeries(IDbConnection db, int aniDbId, int tvdbId)
    {
        db.Execute(
            @"INSERT INTO ""Series"" (""AniDbId"", ""TvdbId"", ""TmdbId"", ""Title"", ""CleanTitle"", ""TitleSlug"", ""Status"", ""Images"", ""Path"", ""Monitored"",
                                      ""SeasonFolder"", ""Runtime"", ""OriginalLanguage"", ""MonitorNewItems"", ""MalIds"", ""AniListIds"")
              VALUES (@AniDbId, @TvdbId, 0, 'Title', 'title', @Slug, 1, '[]', @Path, @Monitored, @SeasonFolder, 0, 1, 0, '[]', '[]')",
            new { AniDbId = aniDbId, TvdbId = tvdbId, Slug = $"title-{aniDbId}", Path = $"/series/{aniDbId}", Monitored = true, SeasonFolder = true });
    }

    private static void InsertEpisode(IDbConnection db, int aniDbEpisodeId)
    {
        db.Execute(
            @"INSERT INTO ""Episodes"" (""AniDbEpisodeId"", ""SeriesId"", ""SeasonNumber"", ""EpisodeNumber"", ""Monitored"", ""EpisodeFileId"", ""Runtime"")
              VALUES (@AniDbEpisodeId, 1, 1, 1, @Monitored, 0, 0)",
            new { AniDbEpisodeId = aniDbEpisodeId, Monitored = true });
    }
}
