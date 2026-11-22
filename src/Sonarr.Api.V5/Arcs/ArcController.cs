using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using NzbDrone.Core.Tv;
using Sonarr.Http;
using Sonarr.Http.REST;

namespace Sonarr.Api.V5.Arcs;

[V5ApiController]
public class ArcController : Controller
{
    private readonly IArcService _arcService;
    private readonly ISeriesService _seriesService;

    public ArcController(IArcService arcService, ISeriesService seriesService)
    {
        _arcService = arcService;
        _seriesService = seriesService;
    }

    [HttpGet]
    [Produces("application/json")]
    public Ok<List<ArcResource>> GetArcs([FromQuery] int seriesId)
    {
        // Throws ModelNotFoundException, which the error pipeline maps to 404.
        _seriesService.GetSeries(seriesId);

        return TypedResults.Ok(_arcService.GetArcs(seriesId).Select(a => a.ToResource()).ToList());
    }

    // Replaces the manual arcs of the entry; an empty list reverts to the computed arcs.
    [HttpPut]
    [Consumes("application/json")]
    [Produces("application/json")]
    public Ok<List<ArcResource>> SetArcs([FromQuery] int seriesId, [FromBody] List<ArcResource> resources)
    {
        _seriesService.GetSeries(seriesId);

        if (resources.Any(r => string.IsNullOrWhiteSpace(r.Name) || r.StartEpisode > r.EndEpisode))
        {
            throw new BadRequestException("Arcs need a name and a start episode not after the end episode");
        }

        var arcs = _arcService.SetManualArcs(seriesId, resources.Select(r => r.ToModel()).ToList());

        return TypedResults.Ok(arcs.Select(a => a.ToResource()).ToList());
    }
}
