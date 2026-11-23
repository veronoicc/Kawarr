using System;
using System.Collections.Generic;
using System.Linq;
using FluentValidation;
using Microsoft.AspNetCore.Mvc;
using NzbDrone.Core.Datastore;
using NzbDrone.Core.ImportLists.Exclusions;
using NzbDrone.Core.MetadataSource.Mappings;
using Sonarr.Api.V3.Series;
using Sonarr.Http;
using Sonarr.Http.Extensions;
using Sonarr.Http.REST;
using Sonarr.Http.REST.Attributes;

namespace Sonarr.Api.V3.ImportLists
{
    [V3ApiController]
    public class ImportListExclusionController : RestController<ImportListExclusionResource>
    {
        private readonly IImportListExclusionService _importListExclusionService;
        private readonly IAnimeMappingService _mappingService;

        public ImportListExclusionController(IImportListExclusionService importListExclusionService,
                                             IAnimeMappingService mappingService,
                                             ImportListExclusionExistsValidator importListExclusionExistsValidator)
        {
            _importListExclusionService = importListExclusionService;
            _mappingService = mappingService;

            // Either id works on write; a missing aniDbId is resolved from tvdbId in the action.
            SharedValidator.RuleFor(c => c.AniDbId).NotEmpty().When(c => c.TvdbId == 0);
            SharedValidator.RuleFor(c => c.AniDbId).SetValidator(importListExclusionExistsValidator).When(c => c.AniDbId != 0);

            SharedValidator.RuleFor(c => c.Title).NotEmpty();
        }

        protected override ImportListExclusionResource GetResourceById(int id)
        {
            return _importListExclusionService.Get(id).ToResource(TvdbIdFor);
        }

        [HttpGet]
        [Produces("application/json")]
        [Obsolete("Deprecated")]
        public List<ImportListExclusionResource> GetImportListExclusions()
        {
            return _importListExclusionService.All().ToResource(TvdbIdFor);
        }

        private int TvdbIdFor(int aniDbId)
        {
            return _mappingService.FindByAniDbId(aniDbId)?.TvdbId ?? 0;
        }

        [HttpGet("paged")]
        [Produces("application/json")]
        public PagingResource<ImportListExclusionResource> GetImportListExclusionsPaged([FromQuery] PagingRequestResource paging)
        {
            var pagingResource = new PagingResource<ImportListExclusionResource>(paging);
            var pageSpec = pagingResource.MapToPagingSpec<ImportListExclusionResource, ImportListExclusion>(
                new HashSet<string>(StringComparer.OrdinalIgnoreCase)
                {
                    "id",
                    "title",
                    "aniDbId"
                },
                "id",
                SortDirection.Descending);

            return pageSpec.ApplyToPage(_importListExclusionService.Paged, e => e.ToResource(TvdbIdFor));
        }

        [RestPostById]
        [Consumes("application/json")]
        public ActionResult<ImportListExclusionResource> AddImportListExclusion([FromBody] ImportListExclusionResource resource)
        {
            ResolveAniDbId(resource);

            var importListExclusion = _importListExclusionService.Add(resource.ToModel());

            return Created(importListExclusion.Id);
        }

        [RestPutById]
        [Consumes("application/json")]
        public ActionResult<ImportListExclusionResource> UpdateImportListExclusion([FromBody] ImportListExclusionResource resource)
        {
            ResolveAniDbId(resource);

            _importListExclusionService.Update(resource.ToModel());
            return Accepted(resource.Id);
        }

        // Legacy clients send only tvdbId; resolve it like POST /series does and re-apply the duplicate check the validator skips for them.
        [NonAction]
        public void ResolveAniDbId(ImportListExclusionResource resource)
        {
            if (resource.AniDbId != 0)
            {
                return;
            }

            resource.AniDbId = TvdbToAniDbResolver.Resolve(_mappingService, resource.TvdbId);

            if (_importListExclusionService.All().Exists(v => v.AniDbId == resource.AniDbId && v.Id != resource.Id))
            {
                throw new BadRequestException("This exclusion has already been added.");
            }
        }

        [RestDeleteById]
        public void DeleteImportListExclusion(int id)
        {
            _importListExclusionService.Delete(id);
        }

        [HttpDelete("bulk")]
        [Produces("application/json")]
        public object DeleteImportListExclusions([FromBody] ImportListExclusionBulkResource resource)
        {
            _importListExclusionService.Delete(resource.Ids.ToList());

            return new { };
        }
    }
}
