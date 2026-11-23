using System.Collections.Generic;
using System.Linq;
using Kawarr.Http;
using Microsoft.AspNetCore.Mvc;
using NzbDrone.Core.MediaCover;
using NzbDrone.Core.MetadataSource;
using NzbDrone.Core.Organizer;
using NzbDrone.Core.SeriesStats;

namespace Kawarr.Api.V3.Series
{
    [V3ApiController("series/lookup")]
    public class SeriesLookupController : Controller
    {
        private readonly ISearchForNewSeries _searchProxy;
        private readonly IBuildFileNames _fileNameBuilder;
        private readonly IMapCoversToLocal _coverMapper;

        public SeriesLookupController(ISearchForNewSeries searchProxy, IBuildFileNames fileNameBuilder, IMapCoversToLocal coverMapper)
        {
            _searchProxy = searchProxy;
            _fileNameBuilder = fileNameBuilder;
            _coverMapper = coverMapper;
        }

        [HttpGet]
        public IEnumerable<SeriesResource> Search([FromQuery] string term)
        {
            var results = _searchProxy.SearchForNewSeries(term);
            return MapToResource(results);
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
                resource.Folders = new List<SeriesFolderResource>();
                resource.Statistics = new SeriesStatistics().ToResource(resource.Seasons);
                resource.Translations = currentSeries.Translations.ToResource();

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
}
