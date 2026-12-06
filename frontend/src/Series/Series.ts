import ModelBase from 'App/ModelBase';
import ReleaseType from 'InteractiveImport/ReleaseType';
import Language from 'Language/Language';
import Quality from 'Quality/Quality';

export type SeriesMonitor =
  | 'all'
  | 'future'
  | 'missing'
  | 'existing'
  | 'recent'
  | 'pilot'
  | 'firstSeason'
  | 'lastSeason'
  | 'monitorSpecials'
  | 'unmonitorSpecials'
  | 'none';

export type SeriesStatus =
  | 'continuing'
  | 'ended'
  | 'upcoming'
  | 'deleted'
  | 'unknown';

export type MonitorNewItems = 'all' | 'none';

export type AnimeFormat =
  | 'unknown'
  | 'tvSeries'
  | 'tvShort'
  | 'ova'
  | 'ona'
  | 'movie'
  | 'tvSpecial'
  | 'musicVideo'
  | 'other';

export type AnimeSeason = 'unknown' | 'winter' | 'spring' | 'summer' | 'fall';

export type AudioPreference = 'default' | 'original' | 'dub' | 'dualAudio';

export type MonitorNewEntries =
  | 'none'
  | 'newCoursOnly'
  | 'mainStory'
  | 'everything';

export type CoverType = 'poster' | 'banner' | 'fanart' | 'season';

export interface Image {
  coverType: CoverType;
  url: string;
  remoteUrl: string;
}

export interface Statistics {
  seasonCount: number;
  episodeCount: number;
  episodeFileCount: number;
  percentOfEpisodes: number;
  previousAiring?: Date;
  releaseGroups: string[];
  releaseTypes: ReleaseType[];
  episodeFileQualities: Quality[];
  sizeOnDisk: number;
  totalEpisodeCount: number;
  monitoredEpisodeCount: number;
}

export interface Season {
  monitored: boolean;
  seasonNumber: number;
  statistics: Statistics;
  title?: string;
}

export interface Ratings {
  votes: number;
  value: number;
}

export interface AlternateTitle {
  title: string;
  language?: string;
  type?: string;
}

export interface SeriesAddOptions {
  monitor: SeriesMonitor;
  searchForMissingEpisodes: boolean;
  searchForCutoffUnmetEpisodes: boolean;
  addFranchise?: boolean;
  monitorNewEntries?: MonitorNewEntries;
}

export interface Translation {
  language: Language;
  title: string;
  overview: string;
}

interface Series extends ModelBase {
  added: string;
  alternateTitles: AlternateTitle[];
  cleanTitle: string;
  ended: boolean;
  firstAired?: string;
  lastAired?: string;
  genres: string[];
  images: Image[];
  imdbId?: string;
  monitored: boolean;
  monitorNewItems: MonitorNewItems;
  originalLanguage: Language;
  language: Language;
  overview: string;
  path: string;
  pendingPath?: string;
  previousAiring?: string;
  nextAiring?: string;
  qualityProfileId: number;
  ratings: Ratings;
  rootFolderPath: string;
  runtime: number;
  seasonFolder: boolean;
  seasons: Season[];
  sortTitle: string;
  statistics?: Statistics;
  status: SeriesStatus;
  tags: number[];
  title: string;
  originalTitle?: string;
  titleSlug: string;
  tvdbId: number;
  tmdbId: number;
  malIds?: number[];
  aniListIds?: number[];
  translations: Translation[];
  year: number;
  addOptions: SeriesAddOptions;
  aniDbId: number;
  franchiseId: number;
  format: AnimeFormat;
  titleRomaji?: string;
  titleEnglish?: string;
  titleNative?: string;
  mainTitleOverride?: string;
  animeSeason: AnimeSeason;
  seasonYear?: number;
  broadcastDay?: string;
  broadcastTimeJst?: string;
  studios?: string[];
  sourceMaterial?: string;
  isAdult: boolean;
  absoluteOffset: number;
  absoluteOffsetOverride?: number;
  episodeCount: number;
  audioPreference: AudioPreference;
  skipFiller: boolean;
  skipRecap: boolean;
  animeScheduleRoute?: string;
  groupStalled: boolean;
}

export default Series;
