using System.Collections.Generic;
using System.Linq;
using NLog;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.Messaging.Events;
using NzbDrone.Core.MetadataSource.Tmdb;
using NzbDrone.Core.Tv.Events;

namespace NzbDrone.Core.Tv
{
    public interface IArcService
    {
        List<Arc> GetArcs(int seriesId);
        void Recompute(int seriesId);
        List<Arc> SetManualArcs(int seriesId, List<Arc> arcs);
    }

    // Story arcs of long-running entries, derived from the TMDB (else TVDB) season an episode maps to.
    public class ArcService : IArcService, IHandle<SeriesDeletedEvent>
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

        // Keeps computed arc rows stable: the new arcs are built first (nothing is deleted if that fails), then rows are updated in place.
        public void Recompute(int seriesId)
        {
            var stored = _arcRepository.FindBySeriesId(seriesId);
            var computed = stored.Where(a => a.Source != ArcSource.Manual).ToList();

            // Manual arcs replace the computed ones for the entry.
            if (stored.Any(a => a.Source == ArcSource.Manual))
            {
                _arcRepository.DeleteMany(computed);
                return;
            }

            var desired = Build(seriesId, computed);
            var update = new List<Arc>();
            var insert = new List<Arc>();

            foreach (var arc in desired)
            {
                var existing = computed.FirstOrDefault(a => a.Order == arc.Order);

                if (existing == null)
                {
                    insert.Add(arc);
                }
                else if (existing.Name != arc.Name || existing.StartEpisode != arc.StartEpisode || existing.EndEpisode != arc.EndEpisode || existing.Source != arc.Source)
                {
                    existing.Name = arc.Name;
                    existing.StartEpisode = arc.StartEpisode;
                    existing.EndEpisode = arc.EndEpisode;
                    existing.Source = arc.Source;
                    update.Add(existing);
                }
            }

            _arcRepository.DeleteMany(computed.Where(a => desired.None(d => d.Order == a.Order)).ToList());

            if (update.Any())
            {
                _arcRepository.UpdateMany(update);
            }

            if (insert.Any())
            {
                _arcRepository.InsertMany(insert);
            }
        }

        // Replaces all arcs with the manual ones; an empty list drops the manual arcs and returns the entry to computed arcs.
        public List<Arc> SetManualArcs(int seriesId, List<Arc> arcs)
        {
            var stored = _arcRepository.FindBySeriesId(seriesId);

            if (arcs.Any())
            {
                _arcRepository.DeleteMany(stored);
                _arcRepository.InsertMany(arcs.Select((a, index) => new Arc
                {
                    SeriesId = seriesId,
                    Name = a.Name,
                    Order = index + 1,
                    StartEpisode = a.StartEpisode,
                    EndEpisode = a.EndEpisode,
                    Source = ArcSource.Manual
                }).ToList());
            }
            else
            {
                _arcRepository.DeleteMany(stored.Where(a => a.Source == ArcSource.Manual).ToList());
                Recompute(seriesId);
            }

            return GetArcs(seriesId);
        }

        public void Handle(SeriesDeletedEvent message)
        {
            foreach (var series in message.Series)
            {
                _arcRepository.DeleteMany(_arcRepository.FindBySeriesId(series.Id));
            }
        }

        private List<Arc> Build(int seriesId, List<Arc> computed)
        {
            var regular = _episodeService.GetEpisodeBySeries(seriesId).Where(e => e.EpisodeType == AniDbEpisodeType.Regular).ToList();

            if (regular.Count <= MinEpisodesForArcs)
            {
                return new List<Arc>();
            }

            var series = _seriesService.GetSeries(seriesId);
            var useTmdbNames = series.TmdbId > 0 && !string.IsNullOrWhiteSpace(_configService.TmdbApiKey);

            return regular.Where(e => (e.TmdbSeasonNumber ?? e.TvdbSeasonNumber).HasValue)
                          .GroupBy(e => e.TmdbSeasonNumber ?? e.TvdbSeasonNumber.Value)
                          .OrderBy(g => g.Key)
                          .Select((g, index) =>
                          {
                              var source = g.Any(e => e.TmdbSeasonNumber.HasValue) ? ArcSource.Tmdb : ArcSource.Tvdb;
                              var start = g.Min(e => e.EpisodeNumber);

                              return new Arc
                              {
                                  SeriesId = seriesId,
                                  Name = ArcName(series, g.Key, source, index + 1, start, computed, useTmdbNames),
                                  Order = index + 1,
                                  StartEpisode = start,
                                  EndEpisode = g.Max(e => e.EpisodeNumber),
                                  Source = source
                              };
                          })
                          .ToList();
        }

        // A stored real name of the same arc is reused; TMDB is only asked for arcs seen for the first time.
        private string ArcName(Series series, int season, ArcSource source, int order, int start, List<Arc> computed, bool useTmdb)
        {
            var fallback = $"Arc {season}";
            var known = computed.FirstOrDefault(a => a.Order == order && a.Source == source && a.StartEpisode == start);

            if (known != null && known.Name != fallback)
            {
                return known.Name;
            }

            if (useTmdb && source == ArcSource.Tmdb)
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

            return fallback;
        }
    }
}
