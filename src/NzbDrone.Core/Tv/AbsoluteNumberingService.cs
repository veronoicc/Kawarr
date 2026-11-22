using System.Collections.Generic;
using System.Linq;
using NzbDrone.Core.Franchises;
using NzbDrone.Core.Messaging.Events;
using NzbDrone.Core.Tv.Events;

namespace NzbDrone.Core.Tv
{
    public interface IAbsoluteNumberingService
    {
        void Recompute(int franchiseId);
    }

    // Continues absolute numbering across the franchise main story chain: an entry's offset is the episode count of every chain entry before it.
    public class AbsoluteNumberingService : IAbsoluteNumberingService, IHandle<SeriesEditedEvent>
    {
        private readonly IFranchiseService _franchiseService;
        private readonly ISeriesService _seriesService;
        private readonly IEpisodeService _episodeService;

        public AbsoluteNumberingService(IFranchiseService franchiseService, ISeriesService seriesService, IEpisodeService episodeService)
        {
            _franchiseService = franchiseService;
            _seriesService = seriesService;
            _episodeService = episodeService;
        }

        // The one place that applies the offset (and its user override) to a per-entry episode number.
        public static int? ToAbsolute(Series series, int? episodeNumber)
        {
            return episodeNumber + (series.AbsoluteOffsetOverride ?? series.AbsoluteOffset);
        }

        public void Recompute(int franchiseId)
        {
            var offsets = new Dictionary<int, int>();
            var next = 0;

            foreach (var entry in _franchiseService.GetMainStoryChain(franchiseId))
            {
                offsets[entry.Id] = next;
                next += CountOf(entry, _episodeService.GetEpisodeBySeries(entry.Id));
            }

            foreach (var series in _seriesService.FindByFranchiseId(franchiseId))
            {
                var offset = offsets.GetValueOrDefault(series.Id);

                if (series.AbsoluteOffset != offset)
                {
                    series.AbsoluteOffset = offset;
                    _seriesService.UpdateSeries(series, false, false);
                }

                var changed = new List<Episode>();

                foreach (var episode in _episodeService.GetEpisodeBySeries(series.Id).Where(e => e.EpisodeType == AniDbEpisodeType.Regular))
                {
                    var absolute = ToAbsolute(series, episode.EpisodeNumber);

                    if (episode.AbsoluteEpisodeNumber != absolute)
                    {
                        episode.AbsoluteEpisodeNumber = absolute;
                        changed.Add(episode);
                    }
                }

                if (changed.Any())
                {
                    _episodeService.UpdateMany(changed);
                }
            }
        }

        public void Handle(SeriesEditedEvent message)
        {
            if (message.Series.FranchiseId > 0 && message.Series.AbsoluteOffsetOverride != message.OldSeries.AbsoluteOffsetOverride)
            {
                Recompute(message.Series.FranchiseId);
            }
        }

        private static int CountOf(Series series, List<Episode> episodes)
        {
            return series.EpisodeCount > 0
                ? series.EpisodeCount
                : episodes.Where(e => e.EpisodeType == AniDbEpisodeType.Regular).Select(e => e.EpisodeNumber).DefaultIfEmpty(0).Max();
        }
    }
}
