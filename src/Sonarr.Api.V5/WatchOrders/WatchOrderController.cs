using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using NzbDrone.Core.Datastore.Events;
using NzbDrone.Core.Franchises;
using NzbDrone.Core.MetadataSource.AniDb;
using NzbDrone.Core.MetadataSource.Tmdb;
using NzbDrone.Core.Tv;
using NzbDrone.Core.WatchOrders;
using NzbDrone.SignalR;
using Sonarr.Api.V5.Episodes;
using Sonarr.Api.V5.Franchises;
using Sonarr.Http;
using Sonarr.Http.REST;

namespace Sonarr.Api.V5.WatchOrders;

[V5ApiController]
public class WatchOrderController : Controller
{
    private readonly IWatchOrderService _watchOrderService;
    private readonly IFranchiseService _franchiseService;
    private readonly ISeriesService _seriesService;
    private readonly IEpisodeService _episodeService;
    private readonly IAniDbTitlesService _titles;
    private readonly IBroadcastSignalRMessage _signalRBroadcaster;

    public WatchOrderController(IWatchOrderService watchOrderService,
        IFranchiseService franchiseService,
        ISeriesService seriesService,
        IEpisodeService episodeService,
        IAniDbTitlesService titles,
        IBroadcastSignalRMessage signalRBroadcaster)
    {
        _watchOrderService = watchOrderService;
        _franchiseService = franchiseService;
        _seriesService = seriesService;
        _episodeService = episodeService;
        _titles = titles;
        _signalRBroadcaster = signalRBroadcaster;
    }

    [HttpGet]
    [Produces("application/json")]
    public Ok<List<WatchOrderResource>> GetForFranchise([FromQuery] int franchiseId)
    {
        var orders = _watchOrderService.GetForFranchise(franchiseId);
        var defaultId = _watchOrderService.GetDefault(franchiseId)?.Id;

        return TypedResults.Ok(orders.Select(o => o.ToResource(defaultId)).ToList());
    }

    [HttpGet("{id:int}")]
    [Produces("application/json")]
    public Ok<WatchOrderResource> Get(int id)
    {
        // Throws ModelNotFoundException, which the error pipeline maps to 404.
        return TypedResults.Ok(MapWithItems(_watchOrderService.Get(id)));
    }

    [HttpPost]
    [Consumes("application/json")]
    [Produces("application/json")]
    public Ok<WatchOrderResource> Create([FromBody] WatchOrderCreateResource resource)
    {
        var order = _watchOrderService.CreateCustom(resource.FranchiseId, resource.Name ?? string.Empty, resource.IsRoute, ToModels(resource.Items));

        return TypedResults.Ok(MapWithItems(order));
    }

    [HttpPut("{id:int}")]
    [Consumes("application/json")]
    [Produces("application/json")]
    public Ok<WatchOrderResource> Update(int id, [FromBody] WatchOrderResource resource)
    {
        var order = new WatchOrder { Id = id, Name = resource.Name, IsRoute = resource.IsRoute };

        return TypedResults.Ok(MapWithItems(_watchOrderService.UpdateCustom(order, ToModels(resource.Items))));
    }

    [HttpDelete("{id:int}")]
    public NoContent Delete(int id)
    {
        _watchOrderService.Delete(id);

        return TypedResults.NoContent();
    }

    [HttpPost("{id:int}/copy")]
    [Consumes("application/json")]
    [Produces("application/json")]
    public Ok<WatchOrderResource> Copy(int id, [FromBody] WatchOrderCopyResource resource)
    {
        var name = string.IsNullOrWhiteSpace(resource.Name) ? $"{_watchOrderService.Get(id).Name} (copy)" : resource.Name;

        return TypedResults.Ok(MapWithItems(_watchOrderService.CopyAsCustom(id, name)));
    }

    // Makes the franchise's monitored episodes exactly this order's episodes and monitors every entry holding at least one of them (other entries stay as they are).
    [HttpPost("{id:int}/monitor")]
    [Produces("application/json")]
    public Ok<List<EpisodeResource>> Monitor(int id)
    {
        var result = _watchOrderService.MonitorOrder(id);

        foreach (var series in _seriesService.GetSeries(result.SeriesIds).Where(s => !s.Monitored))
        {
            series.Monitored = true;
            _seriesService.UpdateSeries(series, updateEpisodesToMatchSeason: false);
        }

        var episodes = _episodeService.GetEpisodes(result.ChangedEpisodeIds).ToResource();

        // The episode repository's bulk SetMonitored raises no model events, so the clients are told here.
        if (_signalRBroadcaster.IsConnected)
        {
            foreach (var episode in episodes)
            {
                _signalRBroadcaster.BroadcastMessage(new SignalRMessage
                {
                    Name = "episode",
                    Body = new ResourceChangeMessage<EpisodeResource>(episode, ModelAction.Updated),
                    Action = ModelAction.Updated,
                    Version = 5
                });
            }
        }

        return TypedResults.Ok(episodes);
    }

    [HttpGet("tmdbgroups")]
    [Produces("application/json")]
    public Ok<List<TmdbEpisodeGroupResource>> GetTmdbGroups([FromQuery] int franchiseId)
    {
        try
        {
            var groups = _watchOrderService.ListTmdbGroups(franchiseId);

            return TypedResults.Ok(groups.Select(g => new TmdbEpisodeGroupResource
            {
                Id = g.Id,
                Name = g.Name,
                Type = g.Type,
                EpisodeCount = g.EpisodeCount,
                GroupCount = g.GroupCount
            }).ToList());
        }
        catch (TmdbNotConfiguredException ex)
        {
            throw new BadRequestException(ex.Message);
        }
    }

    [HttpPost("tmdbimport")]
    [Consumes("application/json")]
    [Produces("application/json")]
    public Ok<TmdbImportResultResource> ImportTmdbGroup([FromBody] TmdbImportRequestResource resource)
    {
        if (string.IsNullOrWhiteSpace(resource.GroupId))
        {
            throw new BadRequestException("A TMDB episode group id is required");
        }

        try
        {
            var result = _watchOrderService.ImportTmdbGroup(resource.FranchiseId, resource.GroupId);

            return TypedResults.Ok(new TmdbImportResultResource { Order = MapWithItems(result.Order), UnmappedCount = result.UnmappedCount });
        }
        catch (TmdbNotConfiguredException ex)
        {
            throw new BadRequestException(ex.Message);
        }
    }

    private static List<WatchOrderItem> ToModels(List<WatchOrderItemResource>? items)
    {
        return (items ?? []).Select(i => i.ToModel()).ToList();
    }

    // Items resolved against the franchise's library entries; AniDB ids outside the library carry their title from the titles dump.
    private WatchOrderResource MapWithItems(WatchOrder order)
    {
        var resource = order.ToResource(_watchOrderService.GetDefault(order.FranchiseId)?.Id);
        var entries = _seriesService.FindByFranchiseId(order.FranchiseId).ToDictionary(s => s.AniDbId);
        var episodes = _episodeService.GetEpisodesBySeries(entries.Values.Select(s => s.Id).ToList())
            .GroupBy(e => e.SeriesId)
            .ToDictionary(g => g.Key, g => g.ToDictionary(EpisodeKey, e => e, StringComparer.OrdinalIgnoreCase));

        resource.Items = order.Items.Select(item =>
        {
            var entry = entries.GetValueOrDefault(item.AniDbId);
            var episode = entry != null && episodes.TryGetValue(entry.Id, out var byNumber)
                ? byNumber.GetValueOrDefault(item.AniDbEpisodeNumber)
                : null;

            return new WatchOrderItemResource
            {
                Position = item.Position,
                AniDbId = item.AniDbId,
                AniDbEpisodeNumber = item.AniDbEpisodeNumber,
                Note = item.Note,
                InLibrary = episode != null,
                SeriesId = entry?.Id,
                SeriesTitle = entry?.Title ?? _titles.GetTitles(item.AniDbId).MainTitle(),
                EpisodeId = episode?.Id,
                EpisodeTitle = episode?.Title,
                SeasonNumber = episode?.SeasonNumber,
                EpisodeNumber = episode?.EpisodeNumber,
                Monitored = episode?.Monitored ?? false,
                HasFile = episode?.HasFile ?? false
            };
        }).ToList();

        return resource;
    }

    private static string EpisodeKey(Episode episode)
    {
        return string.IsNullOrWhiteSpace(episode.AniDbEpisodeNumber) ? episode.EpisodeNumber.ToString() : episode.AniDbEpisodeNumber;
    }
}
