using NzbDrone.Core.Franchises;
using NzbDrone.Core.MetadataSource.AniDb;
using NzbDrone.Core.Tv;
using Sonarr.Http.REST;

namespace Sonarr.Api.V5.Franchises;

public class FranchiseResource : RestResource
{
    public string? Title { get; set; }
    public int RootAniDbId { get; set; }
    public MonitorNewEntriesType MonitorNewEntries { get; set; }
    public int QualityProfileId { get; set; }
    public string? RootFolderPath { get; set; }
    public HashSet<int>? Tags { get; set; }
    public int? DefaultWatchOrderId { get; set; }
    public string? Path { get; set; }

    // Only filled by GET /franchise/{id}
    public List<FranchiseEntryResource>? Entries { get; set; }
    public List<FranchiseRelationResource>? Relations { get; set; }
}

public class FranchiseEntryResource
{
    public int SeriesId { get; set; }
    public int AniDbId { get; set; }
    public string? Title { get; set; }
    public AnimeFormat Format { get; set; }
    public SeriesStatusType Status { get; set; }
    public DateTime? FirstAired { get; set; }
    public int EpisodeCount { get; set; }
    public bool Monitored { get; set; }
}

public class FranchiseRelationResource
{
    public int AniDbId { get; set; }
    public int RelatedAniDbId { get; set; }
    public AnimeRelationType RelationType { get; set; }
    public string? RawType { get; set; }
    public bool InLibrary { get; set; }
    public int? SeriesId { get; set; }
    public string? RelatedTitle { get; set; }
}

public static class FranchiseResourceMapper
{
    public static FranchiseResource ToResource(this Franchise model)
    {
        return new FranchiseResource
        {
            Id = model.Id,
            Title = model.Title,
            RootAniDbId = model.RootAniDbId,
            MonitorNewEntries = model.MonitorNewEntries,
            QualityProfileId = model.QualityProfileId,
            RootFolderPath = model.RootFolderPath,
            Tags = model.Tags,
            DefaultWatchOrderId = model.DefaultWatchOrderId,
            Path = model.Path
        };
    }

    public static FranchiseEntryResource ToEntryResource(this NzbDrone.Core.Tv.Series model)
    {
        return new FranchiseEntryResource
        {
            SeriesId = model.Id,
            AniDbId = model.AniDbId,
            Title = model.Title,
            Format = model.Format,
            Status = model.Status,
            FirstAired = model.FirstAired,
            EpisodeCount = model.EpisodeCount,
            Monitored = model.Monitored
        };
    }

    // The dump lists the main title first by type; fall back to any title.
    public static string? MainTitle(this List<AniDbTitle> titles)
    {
        return (titles.FirstOrDefault(t => t.Type == "main") ?? titles.FirstOrDefault())?.Title;
    }
}
