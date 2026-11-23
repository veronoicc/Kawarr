using Kawarr.Http;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using NzbDrone.Common.Cache;
using NzbDrone.Core.MetadataSource.AniList;
using NzbDrone.Core.MetadataSource.Mappings;
using NzbDrone.Core.Tv;

namespace Kawarr.Api.V5.Seasonal;

[V5ApiController]
public class SeasonalController : Controller
{
    private static readonly string[] Seasons = ["WINTER", "SPRING", "SUMMER", "FALL"];

    private readonly IAniListClient _aniList;
    private readonly IAnimeMappingService _mappings;
    private readonly ISeriesService _seriesService;
    private readonly ICached<List<AniListMedia>> _cache;

    public SeasonalController(IAniListClient aniList,
        IAnimeMappingService mappings,
        ISeriesService seriesService,
        ICacheManager cacheManager)
    {
        _aniList = aniList;
        _mappings = mappings;
        _seriesService = seriesService;
        _cache = cacheManager.GetCache<List<AniListMedia>>(GetType(), "seasons");
    }

    [HttpGet]
    [Produces("application/json")]
    public Results<Ok<List<SeasonalResource>>, BadRequest<string>> Get(string season, int year)
    {
        season = season?.ToUpperInvariant() ?? string.Empty;

        if (!Seasons.Contains(season))
        {
            return TypedResults.BadRequest("season must be one of WINTER, SPRING, SUMMER, FALL");
        }

        if (year < 1940 || year > DateTime.UtcNow.Year + 2)
        {
            return TypedResults.BadRequest("year must be between 1940 and two years from now");
        }

        // AniList data is cached 6 h; mappings and library state are joined per request so adds show up immediately.
        var media = _cache.Get($"{season}-{year}", () => _aniList.GetSeason(season, year), TimeSpan.FromHours(6));
        var library = _seriesService.GetAllSeries().Where(s => s.AniDbId > 0).ToDictionary(s => s.AniDbId);

        var result = media.Select(m =>
        {
            var aniDbId = _mappings.FindByAniListId(m.Id)?.AniDbId;
            var resource = m.ToResource(aniDbId);

            if (aniDbId.HasValue && library.TryGetValue(aniDbId.Value, out var series))
            {
                resource.InLibrary = true;
                resource.SeriesId = series.Id;
                resource.TitleSlug = series.TitleSlug;
            }

            return resource;
        }).ToList();

        return TypedResults.Ok(result);
    }
}
