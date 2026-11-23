using System.Linq;
using Kawarr.Http.REST;
using NzbDrone.Core.MetadataSource.Mappings;

namespace Kawarr.Api.V3.Series
{
    public static class TvdbToAniDbResolver
    {
        // §10.3: the entry whose Anime-Lists default TVDB season is 1 or "a" (absolute) wins, else any entry with that TVDB id; lowest AniDB id breaks ties.
        public static int Resolve(IAnimeMappingService mappingService, int tvdbId)
        {
            var candidates = mappingService.FindByTvdbId(tvdbId).OrderBy(m => m.AniDbId).ToList();

            var main = candidates.FirstOrDefault(m => m.AnimeListsMapping?.DefaultTvdbSeason is "1" or "a") ?? candidates.FirstOrDefault();

            if (main == null)
            {
                throw new BadRequestException($"No AniDB entry maps to TVDB id {tvdbId}");
            }

            return main.AniDbId;
        }
    }
}
