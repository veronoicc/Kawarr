using System;
using System.Linq;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.DecisionEngine.Specifications
{
    // Established group = the release group shared by the two highest-numbered regular episodes of the entry
    // that have a file. Other groups wait until AirDateUtc + GroupFallbackHours, then are accepted and flag the entry as stalled.
    public class GroupConsistencySpecification : IDownloadDecisionEngineSpecification
    {
        private readonly IEpisodeService _episodeService;
        private readonly ISeriesService _seriesService;
        private readonly IConfigService _configService;

        public GroupConsistencySpecification(IEpisodeService episodeService, ISeriesService seriesService, IConfigService configService)
        {
            _episodeService = episodeService;
            _seriesService = seriesService;
            _configService = configService;
        }

        public SpecificationPriority Priority => SpecificationPriority.Database;
        public RejectionType Type => RejectionType.Temporary;

        public DownloadSpecDecision IsSatisfiedBy(RemoteEpisode subject, ReleaseDecisionInformation information)
        {
            var series = subject.Series;
            var group = subject.ParsedEpisodeInfo?.ReleaseGroup;

            if (series.Status != SeriesStatusType.Continuing ||
                subject.ParsedEpisodeInfo.FullSeason ||
                string.IsNullOrWhiteSpace(group) ||
                subject.Episodes.Count == 0 ||
                subject.Episodes.Any(e => e.EpisodeType != AniDbEpisodeType.Regular))
            {
                return DownloadSpecDecision.Accept();
            }

            var lastGroups = _episodeService.EpisodesWithFiles(series.Id)
                .Where(e => e.EpisodeType == AniDbEpisodeType.Regular && e.EpisodeFileId != 0)
                .OrderByDescending(e => e.EpisodeNumber)
                .Take(2)
                .Select(e => e.EpisodeFile?.Value?.ReleaseGroup)
                .ToList();

            if (lastGroups.Count < 2 ||
                string.IsNullOrWhiteSpace(lastGroups[0]) ||
                !string.Equals(lastGroups[0], lastGroups[1], StringComparison.OrdinalIgnoreCase))
            {
                return DownloadSpecDecision.Accept();
            }

            var established = lastGroups[0];

            if (string.Equals(established, group, StringComparison.OrdinalIgnoreCase))
            {
                SetStalled(series, false);
                return DownloadSpecDecision.Accept();
            }

            var airDates = subject.Episodes.Where(e => e.AirDateUtc.HasValue).Select(e => e.AirDateUtc.Value).ToList();

            if (airDates.Count == 0)
            {
                return DownloadSpecDecision.Accept();
            }

            var until = airDates.Max().AddHours(_configService.GroupFallbackHours);

            if (DateTime.UtcNow < until)
            {
                return DownloadSpecDecision.Reject(DownloadRejectionReason.GroupConsistency, "Waiting for {0} until {1:u}", established, until);
            }

            SetStalled(series, true);
            return DownloadSpecDecision.Accept();
        }

        private void SetStalled(Series series, bool stalled)
        {
            if (series.GroupStalled == stalled)
            {
                return;
            }

            series.GroupStalled = stalled;
            _seriesService.UpdateSeries(series, false, false);
        }
    }
}
