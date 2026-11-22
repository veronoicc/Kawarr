using FluentMigrator;
using NzbDrone.Core.Datastore.Migration.Framework;

namespace NzbDrone.Core.Datastore.Migration
{
    [Migration(242)]
    public class kawarr_domain : NzbDroneMigrationBase
    {
        protected override void MainDbUpgrade()
        {
            // 001 declared TvdbId UNIQUE inline; rebuild the column without it (SQLite) / drop the constraint (PostgreSQL)
            IfDatabase(ProcessorIdConstants.SQLite).Alter.Table("Series").AlterColumn("TvdbId").AsInt32().NotNullable();
            IfDatabase(ProcessorIdConstants.PostgreSQL).Execute.Sql(
                "DO $$ DECLARE r record; BEGIN " +
                "FOR r IN SELECT con.conname FROM pg_constraint con " +
                "JOIN pg_class rel ON rel.oid = con.conrelid " +
                "JOIN pg_attribute a ON a.attrelid = rel.oid AND a.attnum = ANY(con.conkey) " +
                "WHERE rel.relname = 'Series' AND con.contype = 'u' AND a.attname = 'TvdbId' " +
                "LOOP EXECUTE format('ALTER TABLE \"Series\" DROP CONSTRAINT %I', r.conname); END LOOP; END $$;");

            // Tables are empty on a fresh Kawarr install: no data conversion.
            Delete.Index().OnTable("Series").OnColumn("TvdbId");
            Delete.Index().OnTable("Series").OnColumn("TvRageId");
            Delete.Index().OnTable("Series").OnColumn("TvMazeId");

            Delete.Column("SeriesType")
                  .Column("Network")
                  .Column("AirTime")
                  .Column("Certification")
                  .Column("TvRageId")
                  .Column("TvMazeId")
                  .Column("UseSceneNumbering")
                  .Column("SeasonType")
                  .Column("SeasonTypes")
                  .Column("OriginalCountry")
                  .FromTable("Series");

            Delete.Column("SceneAbsoluteEpisodeNumber")
                  .Column("SceneSeasonNumber")
                  .Column("SceneEpisodeNumber")
                  .Column("UnverifiedSceneNumbering")
                  .Column("TvdbId")
                  .FromTable("Episodes");

            Alter.Table("Series")
                 .AddColumn("AniDbId").AsInt32().NotNullable().WithDefaultValue(0)
                 .AddColumn("FranchiseId").AsInt32().NotNullable().WithDefaultValue(0)
                 .AddColumn("Format").AsInt32().NotNullable().WithDefaultValue(0)
                 .AddColumn("Titles").AsString().NotNullable().WithDefaultValue("[]")
                 .AddColumn("TitleRomaji").AsString().Nullable()
                 .AddColumn("TitleEnglish").AsString().Nullable()
                 .AddColumn("TitleNative").AsString().Nullable()
                 .AddColumn("MainTitleOverride").AsString().Nullable()
                 .AddColumn("AnimeSeason").AsInt32().NotNullable().WithDefaultValue(0)
                 .AddColumn("SeasonYear").AsInt32().Nullable()
                 .AddColumn("BroadcastDay").AsInt32().Nullable()
                 .AddColumn("BroadcastTimeJst").AsString().Nullable()
                 .AddColumn("Studios").AsString().NotNullable().WithDefaultValue("[]")
                 .AddColumn("SourceMaterial").AsString().Nullable()
                 .AddColumn("IsAdult").AsBoolean().NotNullable().WithDefaultValue(false)
                 .AddColumn("AbsoluteOffset").AsInt32().NotNullable().WithDefaultValue(0)
                 .AddColumn("AbsoluteOffsetOverride").AsInt32().Nullable()
                 .AddColumn("EpisodeCount").AsInt32().NotNullable().WithDefaultValue(0)
                 .AddColumn("AudioPreference").AsInt32().NotNullable().WithDefaultValue(0)
                 .AddColumn("SkipFiller").AsBoolean().NotNullable().WithDefaultValue(false)
                 .AddColumn("SkipRecap").AsBoolean().NotNullable().WithDefaultValue(false)
                 .AddColumn("AnimeScheduleRoute").AsString().Nullable()
                 .AddColumn("GroupStalled").AsBoolean().NotNullable().WithDefaultValue(false);

            Alter.Table("Episodes")
                 .AddColumn("AniDbEpisodeId").AsInt32().NotNullable().WithDefaultValue(0)
                 .AddColumn("EpisodeType").AsInt32().NotNullable().WithDefaultValue(1)
                 .AddColumn("AniDbEpisodeNumber").AsString().Nullable()
                 .AddColumn("FractionalNumber").AsDecimal().Nullable()
                 .AddColumn("TvdbSeasonNumber").AsInt32().Nullable()
                 .AddColumn("TvdbEpisodeNumber").AsInt32().Nullable()
                 .AddColumn("TmdbSeasonNumber").AsInt32().Nullable()
                 .AddColumn("TmdbEpisodeNumber").AsInt32().Nullable()
                 .AddColumn("TitleRomaji").AsString().Nullable()
                 .AddColumn("TitleEnglish").AsString().Nullable()
                 .AddColumn("TitleNative").AsString().Nullable()
                 .AddColumn("IsFiller").AsBoolean().NotNullable().WithDefaultValue(false)
                 .AddColumn("IsRecap").AsBoolean().NotNullable().WithDefaultValue(false)
                 .AddColumn("StreamAirDateUtc").AsDateTimeOffset().Nullable()
                 .AddColumn("DubAirDateUtc").AsDateTimeOffset().Nullable()
                 .AddColumn("DelayedUntilUtc").AsDateTimeOffset().Nullable();

            // several entries (cours, OVAs, movies) share one TVDB id
            Create.Index().OnTable("Series").OnColumn("TvdbId");
            Execute.Sql("CREATE UNIQUE INDEX \"IX_Series_AniDbId\" ON \"Series\" (\"AniDbId\") WHERE \"AniDbId\" > 0");
            Create.Index().OnTable("Series").OnColumn("FranchiseId");

            // 0 = "no AniDB id yet" (rows not created through the AniDB provider), so uniqueness only applies to real ids
            Execute.Sql("CREATE UNIQUE INDEX \"IX_Episodes_AniDbEpisodeId\" ON \"Episodes\" (\"AniDbEpisodeId\") WHERE \"AniDbEpisodeId\" > 0");

            Create.TableForModel("Franchises")
                  .WithColumn("Title").AsString().NotNullable()
                  .WithColumn("RootAniDbId").AsInt32().NotNullable()
                  .WithColumn("MonitorNewEntries").AsInt32().NotNullable().WithDefaultValue(0)
                  .WithColumn("QualityProfileId").AsInt32().NotNullable().WithDefaultValue(0)
                  .WithColumn("RootFolderPath").AsString().Nullable()
                  .WithColumn("Tags").AsString().NotNullable().WithDefaultValue("[]")
                  .WithColumn("DefaultWatchOrderId").AsInt32().Nullable()
                  .WithColumn("Path").AsString().Nullable();

            Create.TableForModel("AnimeRelations")
                  .WithColumn("AniDbId").AsInt32().NotNullable()
                  .WithColumn("RelatedAniDbId").AsInt32().NotNullable()
                  .WithColumn("RelationType").AsInt32().NotNullable()
                  .WithColumn("RawType").AsString().Nullable();

            Create.Index().OnTable("AnimeRelations").OnColumn("AniDbId");
            Create.Index().OnTable("AnimeRelations").OnColumn("RelatedAniDbId");

            Create.TableForModel("Arcs")
                  .WithColumn("SeriesId").AsInt32().NotNullable()
                  .WithColumn("Name").AsString().NotNullable()
                  .WithColumn("Order").AsInt32().NotNullable()
                  .WithColumn("StartEpisode").AsInt32().NotNullable()
                  .WithColumn("EndEpisode").AsInt32().NotNullable()
                  .WithColumn("Source").AsInt32().NotNullable();

            Create.Index().OnTable("Arcs").OnColumn("SeriesId");
        }
    }
}
