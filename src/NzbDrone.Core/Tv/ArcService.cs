using System.Collections.Generic;
using System.Linq;
using NLog;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.MetadataSource.Tmdb;

namespace NzbDrone.Core.Tv
{
    public interface IArcService
    {
        List<Arc> GetArcs(int seriesId);
        void Recompute(int seriesId);
        List<Arc> SetManualArcs(int seriesId, List<Arc> arcs);
    }

    // Story arcs of long-running entries, derived from the TMDB (else TVDB) season an episode maps to.
    public class ArcService : IArcService
    {
        // Entries up to this many regular episodes are not split into arcs.
        private const int MinEpisodesForArcs = 100;

        private readonly IArcRepository _arcRepository;
        private readonly ISeriesService _seriesService;
        private readonly IEpisodeService _episodeService;
        private readonly ITmdbClient _tmdbClient;
        private readonly IConfigService _configService;
        private readonly Logger _logger;

        public ArcService(IArcRepository arcRepository,
                          ISeriesService seriesService,
                          IEpisodeService episodeService,
                          ITmdbClient tmdbClient,
                          IConfigService configService,
                          Logger logger)
        {
            _arcRepository = arcRepository;
            _seriesService = seriesService;
            _episodeService = episodeService;
            _tmdbClient = tmdbClient;
            _configService = configService;
            _logger = logger;
        }

        public List<Arc> GetArcs(int seriesId)
        {
            return _arcRepository.FindBySeriesId(seriesId).OrderBy(a => a.Order).ToList();
        }

        public void Recompute(int seriesId)
        {
            var stored = _arcRepository.FindBySeriesId(seriesId);

            // Manual arcs replace the computed ones for the entry.
            _arcRepository.DeleteMany(stored.Where(a => a.Source != ArcSource.Manual).ToList());

            if (stored.Any(a => a.Source == ArcSource.Manual))
            {
                return;
            }

            var regular = _episodeService.GetEpisodeBySeries(seriesId).Where(e => e.EpisodeType == AniDbEpisodeType.Regular).ToList();

            if (regular.Count <= MinEpisodesForArcs)
            {
                return;
            }

            var series = _seriesService.GetSeries(seriesId);
            var useTmdbNames = series.TmdbId > 0 && !string.IsNullOrWhiteSpace(_configService.TmdbApiKey);

            var arcs = regular.Where(e => (e.TmdbSeasonNumber ?? e.TvdbSeasonNumber).HasValue)
                              .GroupBy(e => e.TmdbSeasonNumber ?? e.TvdbSeasonNumber.Value)
                              .OrderBy(g => g.Key)
                              .Select((g, index) => new Arc
                              {
                                  SeriesId = seriesId,
                                  Name = ArcName(series, g.Key, useTmdbNames && g.Any(e => e.TmdbSeasonNumber.HasValue)),
                                  Order = index + 1,
                                  StartEpisode = g.Min(e => e.EpisodeNumber),
                                  EndEpisode = g.Max(e => e.EpisodeNumber),
                                  Source = g.Any(e => e.TmdbSeasonNumber.HasValue) ? ArcSource.Tmdb : ArcSource.Tvdb
                              })
                              .ToList();

            if (arcs.Any())
            {
                _arcRepository.InsertMany(arcs);
            }
        }

        // Replaces the manual arcs; an empty list returns the entry to computed arcs.
        public List<Arc> SetManualArcs(int seriesId, List<Arc> arcs)
        {
            _arcRepository.DeleteMany(_arcRepository.FindBySeriesId(seriesId).Where(a => a.Source == ArcSource.Manual).ToList());

            var manual = arcs.Select((a, index) => new Arc
            {
                SeriesId = seriesId,
                Name = a.Name,
                Order = index + 1,
                StartEpisode = a.StartEpisode,
                EndEpisode = a.EndEpisode,
                Source = ArcSource.Manual
            }).ToList();

            if (manual.Any())
            {
                _arcRepository.InsertMany(manual);
            }
            else
            {
                Recompute(seriesId);
            }

            return GetArcs(seriesId);
        }

        private string ArcName(Series series, int season, bool useTmdb)
        {
            if (useTmdb)
            {
                try
                {
                    var name = _tmdbClient.GetSeason(series.TmdbId, season)?.Name;

                    if (!string.IsNullOrWhiteSpace(name))
                    {
                        return name;
                    }
                }
                catch (TmdbException ex)
                {
                    _logger.Warn(ex, "Couldn't get the TMDB name of season {0} of {1}", season, series);
                }
            }

            return $"Arc {season}";
        }
    }
}
