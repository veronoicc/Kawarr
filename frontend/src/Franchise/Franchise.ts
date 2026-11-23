import ModelBase from 'App/ModelBase';
import { AnimeFormat, MonitorNewEntries, SeriesStatus } from 'Series/Series';

export type AnimeRelationType =
  | 'unknown'
  | 'sequel'
  | 'prequel'
  | 'sameSetting'
  | 'alternativeSetting'
  | 'alternativeVersion'
  | 'sideStory'
  | 'parentStory'
  | 'summary'
  | 'fullStory'
  | 'character'
  | 'other';

export interface FranchiseEntry {
  seriesId: number;
  aniDbId: number;
  title: string;
  format: AnimeFormat;
  status: SeriesStatus;
  firstAired?: string;
  episodeCount: number;
  monitored: boolean;
}

export interface FranchiseRelation {
  aniDbId: number;
  relatedAniDbId: number;
  relationType: AnimeRelationType;
  rawType?: string;
  inLibrary: boolean;
  seriesId?: number;
  relatedTitle?: string;
}

interface Franchise extends ModelBase {
  title: string;
  rootAniDbId: number;
  monitorNewEntries: MonitorNewEntries;
  qualityProfileId: number;
  rootFolderPath?: string;
  tags?: number[];
  defaultWatchOrderId?: number | null;
  path?: string;
  entries?: FranchiseEntry[];
  relations?: FranchiseRelation[];
}

export default Franchise;
