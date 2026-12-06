import { AniDbEpisodeType } from 'Episode/Episode';
import { SeriesStatus } from 'Series/Series';
import isBefore from 'Utilities/Date/isBefore';

// Mirrors the backend EpisodeAvailability.AiredSql: monitored regular episodes AniDB never dated count as aired once the series has ended.
export default function hasEpisodeAired(
  episode: {
    availableAtUtc?: string;
    monitored: boolean;
    episodeType: AniDbEpisodeType;
  },
  seriesStatus?: SeriesStatus
) {
  return episode.availableAtUtc
    ? isBefore(episode.availableAtUtc)
    : episode.monitored &&
        episode.episodeType === 'regular' &&
        seriesStatus === 'ended';
}
