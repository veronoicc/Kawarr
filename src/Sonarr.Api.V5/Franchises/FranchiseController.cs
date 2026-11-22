using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using NzbDrone.Core.Franchises;
using NzbDrone.Core.MetadataSource.AniDb;
using NzbDrone.Core.Profiles.Qualities;
using NzbDrone.Core.Tv;
using Sonarr.Http;
using Sonarr.Http.REST;

namespace Sonarr.Api.V5.Franchises;

[V5ApiController]
public class FranchiseController : Controller
{
    private readonly IFranchiseService _franchiseService;
    private readonly ISeriesService _seriesService;
    private readonly IAnimeRelationRepository _relationRepository;
    private readonly IQualityProfileService _qualityProfileService;
    private readonly IAniDbTitlesService _titles;

    public FranchiseController(IFranchiseService franchiseService,
        ISeriesService seriesService,
        IAnimeRelationRepository relationRepository,
        IQualityProfileService qualityProfileService,
        IAniDbTitlesService titles)
    {
        _franchiseService = franchiseService;
        _seriesService = seriesService;
        _relationRepository = relationRepository;
        _qualityProfileService = qualityProfileService;
        _titles = titles;
    }

    [HttpGet]
    [Produces("application/json")]
    public Ok<List<FranchiseResource>> GetAll()
    {
        return TypedResults.Ok(_franchiseService.All().Select(f => f.ToResource()).ToList());
    }

    [HttpGet("{id:int}")]
    [Produces("application/json")]
    public Results<Ok<FranchiseResource>, NotFound> Get(int id)
    {
        var franchise = _franchiseService.All().FirstOrDefault(f => f.Id == id);

        if (franchise == null)
        {
            return TypedResults.NotFound();
        }

        var entries = _seriesService.FindByFranchiseId(id)
            .OrderBy(s => s.FirstAired ?? DateTime.MaxValue)
            .ThenBy(s => s.AniDbId)
            .ToList();

        var resource = franchise.ToResource();
        resource.Entries = entries.Select(s => s.ToEntryResource()).ToList();
        resource.Relations = BuildRelations(entries);

        return TypedResults.Ok(resource);
    }

    [HttpPut("{id:int}")]
    [Consumes("application/json")]
    [Produces("application/json")]
    public Results<Ok<FranchiseResource>, NotFound> Update(int id, [FromBody] FranchiseResource resource)
    {
        var franchise = _franchiseService.All().FirstOrDefault(f => f.Id == id);

        if (franchise == null)
        {
            return TypedResults.NotFound();
        }

        if (!_qualityProfileService.Exists(resource.QualityProfileId))
        {
            throw new BadRequestException($"Quality profile {resource.QualityProfileId} does not exist");
        }

        franchise.MonitorNewEntries = resource.MonitorNewEntries;
        franchise.QualityProfileId = resource.QualityProfileId;
        franchise.RootFolderPath = resource.RootFolderPath;
        franchise.Tags = resource.Tags ?? [];
        franchise.DefaultWatchOrderId = resource.DefaultWatchOrderId;

        return TypedResults.Ok(_franchiseService.Update(franchise).ToResource());
    }

    // Relations exactly as AniDB returned them for every entry in the franchise; targets outside the library carry their title from the titles dump.
    private List<FranchiseRelationResource> BuildRelations(List<NzbDrone.Core.Tv.Series> entries)
    {
        var byAniDbId = entries.ToDictionary(s => s.AniDbId);
        var relations = new List<FranchiseRelationResource>();

        foreach (var entry in entries)
        {
            foreach (var relation in _relationRepository.FindByAniDbId(entry.AniDbId))
            {
                // Same-setting links can point at an entry that lives in another franchise.
                var target = byAniDbId.GetValueOrDefault(relation.RelatedAniDbId) ?? _seriesService.FindByAniDbId(relation.RelatedAniDbId);

                relations.Add(new FranchiseRelationResource
                {
                    AniDbId = relation.AniDbId,
                    RelatedAniDbId = relation.RelatedAniDbId,
                    RelationType = relation.RelationType,
                    RawType = relation.RawType,
                    InLibrary = target != null,
                    SeriesId = target?.Id,
                    RelatedTitle = target?.Title ?? _titles.GetTitles(relation.RelatedAniDbId).MainTitle()
                });
            }
        }

        return relations;
    }
}
