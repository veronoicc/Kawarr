using FluentMigrator;
using NzbDrone.Core.Datastore.Migration.Framework;

namespace NzbDrone.Core.Datastore.Migration
{
    [Migration(241)]
    public class kawarr_reference_data : NzbDroneMigrationBase
    {
        protected override void MainDbUpgrade()
        {
            Create.TableForModel("AniDbCache")
                .WithColumn("AniDbId").AsInt32().NotNullable()
                .WithColumn("Xml").AsBinary().NotNullable()
                .WithColumn("FetchedAt").AsDateTimeOffset().NotNullable();

            Create.Index().OnTable("AniDbCache").OnColumn("AniDbId").Ascending().WithOptions().Unique();

            Create.TableForModel("AniDbTitles")
                .WithColumn("AniDbId").AsInt32().NotNullable()
                .WithColumn("Title").AsString().NotNullable()
                .WithColumn("Language").AsString().NotNullable()
                .WithColumn("Type").AsString().NotNullable()
                .WithColumn("CleanTitle").AsString().NotNullable();

            Create.Index().OnTable("AniDbTitles").OnColumn("AniDbId");
            Create.Index().OnTable("AniDbTitles").OnColumn("CleanTitle");

            Create.TableForModel("AnimeIdMappings")
                .WithColumn("AniDbId").AsInt32().NotNullable()
                .WithColumn("AniListId").AsInt32().Nullable()
                .WithColumn("MalId").AsInt32().Nullable()
                .WithColumn("KitsuId").AsInt32().Nullable()
                .WithColumn("TvdbId").AsInt32().Nullable()
                .WithColumn("TmdbTvId").AsInt32().Nullable()
                .WithColumn("TmdbMovieId").AsInt32().Nullable()
                .WithColumn("ImdbId").AsString().Nullable()
                .WithColumn("AnimeListsMapping").AsString().Nullable();

            Create.Index().OnTable("AnimeIdMappings").OnColumn("AniDbId").Ascending().WithOptions().Unique();
            Create.Index().OnTable("AnimeIdMappings").OnColumn("AniListId");
            Create.Index().OnTable("AnimeIdMappings").OnColumn("MalId");
            Create.Index().OnTable("AnimeIdMappings").OnColumn("TvdbId");
            Create.Index().OnTable("AnimeIdMappings").OnColumn("TmdbTvId");
        }
    }
}
