using Microsoft.AspNetCore.Mvc;
using NzbDrone.Core.CustomFormats;
using NzbDrone.Core.Datastore.Events;
using NzbDrone.Core.DecisionEngine.Specifications;
using NzbDrone.Core.Download;
using NzbDrone.Core.MediaFiles.Events;
using NzbDrone.Core.Messaging.Events;
using NzbDrone.Core.Tv;
using NzbDrone.Core.WatchOrders;
using NzbDrone.SignalR;
using Sonarr.Api.V5.EpisodeFiles;
using Sonarr.Api.V5.Series;
using Sonarr.Http.REST;

namespace Sonarr.Api.V5.Episodes;

public abstract class EpisodeControllerWithSignalR : RestControllerWithSignalR<EpisodeResource, Episode>,
                                                     IHandle<EpisodeGrabbedEvent>,
                                                     IHandle<EpisodeImportedEvent>,
                                                     IHandle<EpisodeFileDeletedEvent>
{
    protected readonly IEpisodeService _episodeService;
    protected readonly ISeriesService _seriesService;
    protected readonly IUpgradableSpecification _upgradableSpecification;
    protected readonly ICustomFormatCalculationService _formatCalculator;
    protected readonly IWatchOrderService _watchOrderService;
    private readonly IBroadcastSignalRMessage _broadcaster;

    protected EpisodeControllerWithSignalR(IEpisodeService episodeService,
                                       ISeriesService seriesService,
                                       IUpgradableSpecification upgradableSpecification,
                                       ICustomFormatCalculationService formatCalculator,
                                       IBroadcastSignalRMessage signalRBroadcaster,
                                       IWatchOrderService watchOrderService)
        : base(signalRBroadcaster)
    {
        _episodeService = episodeService;
        _seriesService = seriesService;
        _upgradableSpecification = upgradableSpecification;
        _formatCalculator = formatCalculator;
        _watchOrderService = watchOrderService;
        _broadcaster = signalRBroadcaster;
    }

    protected EpisodeControllerWithSignalR(IEpisodeService episodeService,
                                       ISeriesService seriesService,
                                       IUpgradableSpecification upgradableSpecification,
                                       ICustomFormatCalculationService formatCalculator,
                                       IBroadcastSignalRMessage signalRBroadcaster,
                                       IWatchOrderService watchOrderService,
                                       string resource)
        : base(signalRBroadcaster)
    {
        _episodeService = episodeService;
        _seriesService = seriesService;
        _upgradableSpecification = upgradableSpecification;
        _formatCalculator = formatCalculator;
        _watchOrderService = watchOrderService;
        _broadcaster = signalRBroadcaster;
    }

    protected override EpisodeResource GetResourceById(int id)
    {
        var episode = _episodeService.GetEpisode(id);
        var resource = MapToResource(episode, true, true, true);
        return resource;
    }

    protected EpisodeResource MapToResource(Episode episode, bool includeSeries, bool includeEpisodeFile, bool includeImages)
    {
        var resource = episode.ToResource();

        if (includeSeries || includeEpisodeFile || includeImages)
        {
            var series = episode.Series ?? _seriesService.GetSeries(episode.SeriesId);

            if (includeSeries)
            {
                resource.Series = series.ToResource();
            }

            if (includeEpisodeFile && episode.EpisodeFileId != 0)
            {
                resource.EpisodeFile = episode.EpisodeFile.Value?.ToResource(series, _upgradableSpecification, _formatCalculator);
            }

            if (includeImages)
            {
                resource.Images = episode.Images;
            }
        }

        EpisodeAlternateRoutes.Fill([resource], _seriesService, _watchOrderService);

        return resource;
    }

    protected List<EpisodeResource> MapToResource(List<Episode> episodes, bool includeSeries, bool includeEpisodeFile, bool includeImages)
    {
        var result = episodes.ToResource();

        if (includeSeries || includeEpisodeFile || includeImages)
        {
            var seriesDict = new Dictionary<int, NzbDrone.Core.Tv.Series>();
            for (var i = 0; i < episodes.Count; i++)
            {
                var episode = episodes[i];
                var resource = result[i];

                var series = episode.Series ?? seriesDict.GetValueOrDefault(episodes[i].SeriesId) ?? _seriesService.GetSeries(episodes[i].SeriesId);
                seriesDict[series.Id] = series;

                if (includeSeries)
                {
                    resource.Series = series.ToResource();
                }

                if (includeEpisodeFile && episode.EpisodeFileId != 0)
                {
                    resource.EpisodeFile = episode.EpisodeFile.Value?.ToResource(series, _upgradableSpecification, _formatCalculator);
                }

                if (includeImages)
                {
                    resource.Images = episode.Images;
                }
            }
        }

        EpisodeAlternateRoutes.Fill(result, _seriesService, _watchOrderService);

        return result;
    }

    [NonAction]
    public void Handle(EpisodeGrabbedEvent message)
    {
        if (!_broadcaster.IsConnected)
        {
            return;
        }

        // Mapped as one batch so the watch orders are looked up once per franchise, not once per episode.
        foreach (var resource in MapToResource(message.Episode.Episodes, false, false, false))
        {
            resource.Grabbed = true;

            BroadcastResourceChange(ModelAction.Updated, resource);
        }
    }

    [NonAction]
    public void Handle(EpisodeImportedEvent message)
    {
        BroadcastUpdated(message.EpisodeInfo.Episodes.Select(e => e.Id));
    }

    [NonAction]
    public void Handle(EpisodeFileDeletedEvent message)
    {
        BroadcastUpdated(message.EpisodeFile.Episodes.Value.Select(e => e.Id));
    }

    private void BroadcastUpdated(IEnumerable<int> episodeIds)
    {
        if (!_broadcaster.IsConnected)
        {
            return;
        }

        foreach (var resource in MapToResource(_episodeService.GetEpisodes(episodeIds), true, true, true))
        {
            BroadcastResourceChange(ModelAction.Updated, resource);
        }
    }
}
