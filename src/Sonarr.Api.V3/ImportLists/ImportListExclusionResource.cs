using System;
using System.Collections.Generic;
using System.Linq;
using NzbDrone.Core.ImportLists.Exclusions;
using Sonarr.Http.REST;

namespace Sonarr.Api.V3.ImportLists
{
    public class ImportListExclusionResource : RestResource
    {
        public int AniDbId { get; set; }

        // Legacy v3 key: derived from the anime mappings on read (0 when unmapped), resolved to an AniDB id on write when aniDbId is missing.
        public int TvdbId { get; set; }
        public string Title { get; set; }
    }

    public static class ImportListExclusionResourceMapper
    {
        public static ImportListExclusionResource ToResource(this ImportListExclusion model, Func<int, int> tvdbIdLookup)
        {
            if (model == null)
            {
                return null;
            }

            return new ImportListExclusionResource
            {
                Id = model.Id,
                AniDbId = model.AniDbId,
                TvdbId = tvdbIdLookup(model.AniDbId),
                Title = model.Title,
            };
        }

        public static ImportListExclusion ToModel(this ImportListExclusionResource resource)
        {
            if (resource == null)
            {
                return null;
            }

            return new ImportListExclusion
            {
                Id = resource.Id,
                AniDbId = resource.AniDbId,
                Title = resource.Title
            };
        }

        public static List<ImportListExclusionResource> ToResource(this IEnumerable<ImportListExclusion> filters, Func<int, int> tvdbIdLookup)
        {
            return filters.Select(f => f.ToResource(tvdbIdLookup)).ToList();
        }
    }
}
