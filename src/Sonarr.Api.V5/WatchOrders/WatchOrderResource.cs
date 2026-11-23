using NzbDrone.Core.WatchOrders;
using Sonarr.Http.REST;

namespace Sonarr.Api.V5.WatchOrders;

public class WatchOrderResource : RestResource
{
    public int FranchiseId { get; set; }
    public string? Name { get; set; }
    public WatchOrderKind Kind { get; set; }
    public bool IsRoute { get; set; }

    // Effective default of the franchise (chosen order, community default, first community order or release order); read-only
    public bool IsDefault { get; set; }
    public string? SourceRef { get; set; }
    public DateTime UpdatedAt { get; set; }
    public int ItemCount { get; set; }

    // Only filled by GET /watchorder/{id}, POST and PUT
    public List<WatchOrderItemResource>? Items { get; set; }
}

public class WatchOrderItemResource
{
    public int Position { get; set; }
    public int AniDbId { get; set; }
    public string? AniDbEpisodeNumber { get; set; }
    public string? Note { get; set; }

    // Resolved against the library; read-only
    public bool InLibrary { get; set; }
    public int? SeriesId { get; set; }
    public string? SeriesTitle { get; set; }
    public int? EpisodeId { get; set; }
    public string? EpisodeTitle { get; set; }
    public int? SeasonNumber { get; set; }
    public int? EpisodeNumber { get; set; }
    public bool Monitored { get; set; }
    public bool HasFile { get; set; }
}

public class WatchOrderCreateResource
{
    public int FranchiseId { get; set; }
    public string? Name { get; set; }
    public bool IsRoute { get; set; }
    public List<WatchOrderItemResource>? Items { get; set; }
}

public class WatchOrderCopyResource
{
    public string? Name { get; set; }
}

public class TmdbImportRequestResource
{
    public int FranchiseId { get; set; }
    public string? GroupId { get; set; }
}

public class TmdbImportResultResource
{
    public WatchOrderResource? Order { get; set; }
    public int UnmappedCount { get; set; }
}

public class TmdbEpisodeGroupResource
{
    public string? Id { get; set; }
    public string? Name { get; set; }
    public int Type { get; set; }
    public int EpisodeCount { get; set; }
    public int GroupCount { get; set; }
}

public static class WatchOrderResourceMapper
{
    public static WatchOrderResource ToResource(this WatchOrder model, int? defaultId)
    {
        return new WatchOrderResource
        {
            Id = model.Id,
            FranchiseId = model.FranchiseId,
            Name = model.Name,
            Kind = model.Kind,
            IsRoute = model.IsRoute,
            IsDefault = model.Id == defaultId,
            SourceRef = model.SourceRef,
            UpdatedAt = model.UpdatedAt,
            ItemCount = model.Items.Count
        };
    }

    public static WatchOrderItem ToModel(this WatchOrderItemResource resource)
    {
        return new WatchOrderItem
        {
            AniDbId = resource.AniDbId,
            AniDbEpisodeNumber = resource.AniDbEpisodeNumber,
            Note = resource.Note
        };
    }
}
