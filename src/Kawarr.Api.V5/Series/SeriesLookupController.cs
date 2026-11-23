using Kawarr.Http;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using NzbDrone.Core.ImportLists.Exclusions;
using NzbDrone.Core.MediaCover;
using NzbDrone.Core.MetadataSource;
using NzbDrone.Core.MetadataSource.AniDb;
using NzbDrone.Core.Organizer;
using NzbDrone.Core.SeriesStats;

namespace Kawarr.Api.V5.Series;

[V5ApiController("series/lookup")]
public class SeriesLookupController : Controller
{
    private readonly ISearchForNewSeries _searchProxy;
    private readonly IBuildFileNames _fileNameBuilder;
    private readonly IMapCoversToLocal _coverMapper;
    private readonly IImportListExclusionService _importListExclusionService;
    private readonly ILibraryFolderResolver _folderResolver;

    public SeriesLookupController(ISearchForNewSeries searchProxy, IBuildFileNames fileNameBuilder, IMapCoversToLocal coverMapper, IImportListExclusionService importListExclusionService, ILibraryFolderResolver folderResolver)
    {
        _searchProxy = searchProxy;
        _fileNameBuilder = fileNameBuilder;
        _coverMapper = coverMapper;
        _importListExclusionService = importListExclusionService;
        _folderResolver = folderResolver;
    }

    [HttpGet]
    [Produces("application/json")]
    public Ok<IEnumerable<SeriesResource>> Search([FromQuery] string term, [FromQuery] bool isFolderName = false)
    {
        var results = _searchProxy.SearchForNewSeries(isFolderName ? LibraryFolderResolver.CleanFolderName(term) : term);
        return TypedResults.Ok(MapToResource(results));
    }

    // Entries the video files of a library folder resolve to (library import "add all entries").
    [HttpGet("folder")]
    [Produces("application/json")]
    public Ok<IEnumerable<SeriesResource>> LookupFolder([FromQuery] string path)
    {
        var results = _folderResolver.ResolveAniDbIds(path)
            .SelectMany(_searchProxy.SearchForNewSeriesByAniDbId)
            .ToList();

        return TypedResults.Ok(MapToResource(results));
    }

    private IEnumerable<SeriesResource> MapToResource(IEnumerable<NzbDrone.Core.Tv.Series> series)
    {
        foreach (var currentSeries in series)
        {
            var resource = currentSeries.ToResource();

            _coverMapper.ConvertToLocalUrls(resource.Id, resource.Images, resource.Added);

            var poster = currentSeries.Images.FirstOrDefault(c => c.CoverType == MediaCoverTypes.Poster);

            if (poster != null)
            {
                resource.RemotePoster = poster.RemoteUrl;
            }

            resource.Folder = _fileNameBuilder.GetSeriesFolder(currentSeries);
            resource.Folders = [];
            resource.Statistics = new SeriesStatistics().ToResource(resource.Seasons);
            resource.IsExcluded = _importListExclusionService.FindByAniDbId(currentSeries.AniDbId) is not null;

            foreach (var translation in currentSeries.Translations)
            {
                resource.Folders.Add(new SeriesFolderResource
                {
                    Language = translation.Language,
                    Folder = _fileNameBuilder.GetSeriesFolder(currentSeries, translation.Title)
                });
            }

            yield return resource;
        }
    }
}
