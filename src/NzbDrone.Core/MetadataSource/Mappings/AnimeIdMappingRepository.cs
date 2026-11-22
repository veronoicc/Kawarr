using System.Collections.Generic;
using System.Data;
using System.Linq;
using Dapper;
using NzbDrone.Core.Datastore;
using NzbDrone.Core.Messaging.Events;

namespace NzbDrone.Core.MetadataSource.Mappings
{
    public interface IAnimeIdMappingRepository : IBasicRepository<AnimeIdMapping>
    {
        AnimeIdMapping FindByAniDbId(int aniDbId);
        List<AnimeIdMapping> FindByTvdbId(int tvdbId);
        AnimeIdMapping FindByAniListId(int aniListId);
        AnimeIdMapping FindByMalId(int malId);
        AnimeIdMapping FindByKitsuId(int kitsuId);
        List<AnimeIdMapping> FindByTmdbTvId(int tmdbTvId);
        AnimeIdMapping FindByImdbId(string imdbId);

        // Delete + insert in a single transaction: readers never see a partial table and a failure keeps the old rows.
        void ReplaceAll(IList<AnimeIdMapping> mappings);
    }

    public class AnimeIdMappingRepository : BasicRepository<AnimeIdMapping>, IAnimeIdMappingRepository
    {
        public AnimeIdMappingRepository(IMainDatabase database, IEventAggregator eventAggregator)
            : base(database, eventAggregator)
        {
        }

        public AnimeIdMapping FindByAniDbId(int aniDbId)
        {
            return Query(x => x.AniDbId == aniDbId).FirstOrDefault();
        }

        public List<AnimeIdMapping> FindByTvdbId(int tvdbId)
        {
            return Query(x => x.TvdbId == tvdbId);
        }

        public AnimeIdMapping FindByAniListId(int aniListId)
        {
            return Query(x => x.AniListId == aniListId).FirstOrDefault();
        }

        public AnimeIdMapping FindByMalId(int malId)
        {
            return Query(x => x.MalId == malId).FirstOrDefault();
        }

        public AnimeIdMapping FindByKitsuId(int kitsuId)
        {
            return Query(x => x.KitsuId == kitsuId).FirstOrDefault();
        }

        public List<AnimeIdMapping> FindByTmdbTvId(int tmdbTvId)
        {
            return Query(x => x.TmdbTvId == tmdbTvId);
        }

        public AnimeIdMapping FindByImdbId(string imdbId)
        {
            return Query(x => x.ImdbId == imdbId).FirstOrDefault();
        }

        public void ReplaceAll(IList<AnimeIdMapping> mappings)
        {
            using var conn = _database.OpenConnection();
            using var tran = conn.BeginTransaction(IsolationLevel.ReadCommitted);

            conn.Execute($"DELETE FROM \"{_table}\"", transaction: tran);
            conn.Execute(
                $"INSERT INTO \"{_table}\" (\"AniDbId\", \"AniListId\", \"MalId\", \"KitsuId\", \"TvdbId\", \"TmdbTvId\", \"TmdbMovieId\", \"ImdbId\", \"AnimeListsMapping\") " +
                "VALUES (@AniDbId, @AniListId, @MalId, @KitsuId, @TvdbId, @TmdbTvId, @TmdbMovieId, @ImdbId, @AnimeListsMapping)",
                mappings.ToList(),
                tran);

            tran.Commit();
        }
    }
}
