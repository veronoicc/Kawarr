using Kawarr.Http.REST;
using NzbDrone.Core.Tv;

namespace Kawarr.Api.V5.Arcs;

public class ArcResource : RestResource
{
    public int SeriesId { get; set; }
    public string? Name { get; set; }
    public int Order { get; set; }
    public int StartEpisode { get; set; }
    public int EndEpisode { get; set; }
    public ArcSource Source { get; set; }
}

public static class ArcResourceMapper
{
    public static ArcResource ToResource(this Arc model)
    {
        return new ArcResource
        {
            Id = model.Id,
            SeriesId = model.SeriesId,
            Name = model.Name,
            Order = model.Order,
            StartEpisode = model.StartEpisode,
            EndEpisode = model.EndEpisode,
            Source = model.Source
        };
    }

    public static Arc ToModel(this ArcResource resource)
    {
        return new Arc
        {
            Name = resource.Name!,
            Order = resource.Order,
            StartEpisode = resource.StartEpisode,
            EndEpisode = resource.EndEpisode
        };
    }
}
