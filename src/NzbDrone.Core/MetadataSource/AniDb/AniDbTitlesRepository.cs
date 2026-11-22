using System.Collections.Generic;
using System.Data;
using System.Linq;
using Dapper;
using NzbDrone.Core.Datastore;
using NzbDrone.Core.Messaging.Events;

namespace NzbDrone.Core.MetadataSource.AniDb
{
    public interface IAniDbTitlesRepository : IBasicRepository<AniDbTitle>
    {
        List<AniDbTitle> FindByAniDbId(int aniDbId);
        List<AniDbTitle> FindByCleanTitleContaining(string cleanTerm, int limit);

        // Delete + insert in a single transaction: readers never see a partial table and a failure keeps the old rows.
        void ReplaceAll(IList<AniDbTitle> titles);
    }

    public class AniDbTitlesRepository : BasicRepository<AniDbTitle>, IAniDbTitlesRepository
    {
        public AniDbTitlesRepository(IMainDatabase database, IEventAggregator eventAggregator)
            : base(database, eventAggregator)
        {
        }

        public List<AniDbTitle> FindByAniDbId(int aniDbId)
        {
            return Query(x => x.AniDbId == aniDbId);
        }

        public List<AniDbTitle> FindByCleanTitleContaining(string cleanTerm, int limit)
        {
            var escaped = cleanTerm.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");

            using var conn = _database.OpenConnection();

            return conn.Query<AniDbTitle>(
                $"SELECT * FROM \"{_table}\" WHERE \"CleanTitle\" LIKE @contains ESCAPE '\\' " +
                "ORDER BY CASE WHEN \"CleanTitle\" = @exact THEN 0 WHEN \"CleanTitle\" LIKE @prefix ESCAPE '\\' THEN 1 ELSE 2 END, \"AniDbId\" LIMIT @limit",
                new { exact = cleanTerm, prefix = escaped + "%", contains = "%" + escaped + "%", limit }).ToList();
        }

        public void ReplaceAll(IList<AniDbTitle> titles)
        {
            using var conn = _database.OpenConnection();
            using var tran = conn.BeginTransaction(IsolationLevel.ReadCommitted);

            conn.Execute($"DELETE FROM \"{_table}\"", transaction: tran);
            conn.Execute(
                $"INSERT INTO \"{_table}\" (\"AniDbId\", \"Title\", \"Language\", \"Type\", \"CleanTitle\") VALUES (@AniDbId, @Title, @Language, @Type, @CleanTitle)",
                titles.ToList(),
                tran);

            tran.Commit();
        }
    }
}
