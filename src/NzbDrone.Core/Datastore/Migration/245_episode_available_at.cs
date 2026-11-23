using System.Data;
using System.Globalization;
using FluentMigrator;
using NzbDrone.Core.Datastore.Migration.Framework;

namespace NzbDrone.Core.Datastore.Migration
{
    [Migration(245)]
    public class episode_available_at : NzbDroneMigrationBase
    {
        private const int DefaultStreamingDelayMinutes = 60;

        protected override void MainDbUpgrade()
        {
            Alter.Table("Episodes").AddColumn("AvailableAtUtc").AsDateTimeOffset().Nullable();

            // Rows that predate the column: stream time when known, else the broadcast time plus the configured
            // streaming delay (dub preference and delays apply on the next refresh).
            IfDatabase(ProcessorIdConstants.SQLite).Execute.WithConnection(BackfillSqlite);
            IfDatabase(ProcessorIdConstants.PostgreSQL).Execute.WithConnection(BackfillPostgres);

            Create.Index().OnTable("Episodes").OnColumn("AvailableAtUtc");
        }

        private static void BackfillSqlite(IDbConnection conn, IDbTransaction tran)
        {
            var delay = GetStreamingDelayMinutes(conn, tran);

            Run(conn, tran, $"UPDATE \"Episodes\" SET \"AvailableAtUtc\" = COALESCE(\"StreamAirDateUtc\", strftime('%Y-%m-%d %H:%M:%SZ', \"AirDateUtc\", '+{delay} minutes'))");
        }

        private static void BackfillPostgres(IDbConnection conn, IDbTransaction tran)
        {
            var delay = GetStreamingDelayMinutes(conn, tran);

            Run(conn, tran, $"UPDATE \"Episodes\" SET \"AvailableAtUtc\" = COALESCE(\"StreamAirDateUtc\", \"AirDateUtc\" + make_interval(mins => {delay}))");
        }

        private static int GetStreamingDelayMinutes(IDbConnection conn, IDbTransaction tran)
        {
            using var cmd = conn.CreateCommand();
            cmd.Transaction = tran;
            cmd.CommandText = "SELECT \"Value\" FROM \"Config\" WHERE \"Key\" = 'streamingdelayminutes'";

            return int.TryParse(cmd.ExecuteScalar()?.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var minutes) && minutes >= 0
                ? minutes
                : DefaultStreamingDelayMinutes;
        }

        private static void Run(IDbConnection conn, IDbTransaction tran, string sql)
        {
            using var cmd = conn.CreateCommand();
            cmd.Transaction = tran;
            cmd.CommandText = sql;
            cmd.ExecuteNonQuery();
        }
    }
}
