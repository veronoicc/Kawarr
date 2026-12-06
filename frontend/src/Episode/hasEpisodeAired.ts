import { SeriesStatus } from 'Series/Series';
import isBefore from 'Utilities/Date/isBefore';

// Mirrors the backend EpisodeAvailability.AiredSql: monitored episodes AniDB never dated count as aired once the series has ended.
export default function hasEpisodeAired(
  episode: { availableAtUtc?: string; monitored: boolean },
  seriesStatus?: SeriesStatus
) {
  return episode.availableAtUtc
    ? isBefore(episode.availableAtUtc)
    : episode.monitored && seriesStatus === 'ended';
}
