using NzbDrone.Core.ImportLists.Exclusions;
using Sonarr.Http.REST;

namespace Sonarr.Api.V5.ImportLists;

public class ImportListExclusionResource : RestResource
{
    public int AniDbId { get; set; }
    public string? Title { get; set; }
}

public static class ImportListExclusionResourceMapper
{
    public static ImportListExclusionResource ToResource(this ImportListExclusion model)
    {
        return new ImportListExclusionResource
        {
            Id = model.Id,
            AniDbId = model.AniDbId,
            Title = model.Title,
        };
    }

    public static ImportListExclusion ToModel(this ImportListExclusionResource resource)
    {
        return new ImportListExclusion
        {
            Id = resource.Id,
            AniDbId = resource.AniDbId,
            Title = resource.Title
        };
    }

    public static List<ImportListExclusionResource> ToResource(this IEnumerable<ImportListExclusion> models)
    {
        return models.Select(ToResource).ToList();
    }
}
