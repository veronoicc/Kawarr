using NzbDrone.Core.Tv;
using NzbDrone.Core.WatchOrders;

namespace Sonarr.Api.V5.Episodes;

public static class EpisodeAlternateRoutes
{
    // One watch-order lookup per franchise per call, however many episodes are mapped.
    public static void Fill(IEnumerable<EpisodeResource> resources, ISeriesService seriesService, IWatchOrderService watchOrderService)
    {
        var list = resources.ToList();

        if (list.Count == 0)
        {
            return;
        }

        var franchiseBySeries = seriesService.GetSeries(list.Select(r => r.SeriesId).Distinct()).ToDictionary(s => s.Id, s => s.FranchiseId);
        var alternatesByFranchise = franchiseBySeries.Values.Where(id => id > 0).Distinct().ToDictionary(id => id, watchOrderService.GetAlternateEpisodes);

        foreach (var resource in list)
        {
            if (franchiseBySeries.TryGetValue(resource.SeriesId, out var franchiseId) &&
                alternatesByFranchise.TryGetValue(franchiseId, out var alternates) &&
                alternates.TryGetValue(resource.Id, out var routes))
            {
                resource.AlternateRoutes = routes;
            }
        }
    }
}
