import ModelBase from 'App/ModelBase';
import Series from 'Series/Series';

export type AniDbEpisodeType =
  | 'regular'
  | 'special'
  | 'credit'
  | 'trailer'
  | 'parody'
  | 'other';

interface Episode extends ModelBase {
  seriesId: number;
  episodeFileId: number;
  seasonNumber: number;
  episodeNumber: number;
  airDate: string;
  airDateUtc?: string;
  lastSearchTime?: string;
  runtime: number;
  absoluteEpisodeNumber?: number;
  overview: string;
  title: string;
  episodeFile?: object;
  hasFile: boolean;
  monitored: boolean;
  grabbed?: boolean;
  series?: Series;
  finaleType?: string;
  aniDbEpisodeId?: number;
  episodeType: AniDbEpisodeType;
  aniDbEpisodeNumber?: string;
  fractionalNumber?: number;
  tvdbSeasonNumber?: number;
  tvdbEpisodeNumber?: number;
  tmdbSeasonNumber?: number;
  tmdbEpisodeNumber?: number;
  titleRomaji?: string;
  titleEnglish?: string;
  titleNative?: string;
  isFiller: boolean;
  isRecap: boolean;
  streamAirDateUtc?: string;
  dubAirDateUtc?: string;
  delayedUntilUtc?: string;
  availableAtUtc?: string;
  alternateRoutes?: string[];
}

export default Episode;
