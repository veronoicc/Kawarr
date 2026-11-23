import ModelBase from 'App/ModelBase';

export type WatchOrderKind = 'release' | 'tmdb' | 'community' | 'custom';

export interface WatchOrderItem {
  position: number;
  aniDbId: number;
  aniDbEpisodeNumber: string;
  note?: string;
  inLibrary: boolean;
  seriesId?: number;
  seriesTitle?: string;
  episodeId?: number;
  episodeTitle?: string;
  seasonNumber?: number;
  episodeNumber?: number;
  monitored: boolean;
  hasFile: boolean;
}

interface WatchOrder extends ModelBase {
  franchiseId: number;
  name: string;
  kind: WatchOrderKind;
  isRoute: boolean;
  isDefault: boolean;
  sourceRef?: string;
  updatedAt: string;
  itemCount: number;
  items?: WatchOrderItem[];
}

export interface TmdbEpisodeGroup {
  id: string;
  name: string;
  type: number;
  episodeCount: number;
  groupCount: number;
}

export interface TmdbImportResult {
  order: WatchOrder;
  unmappedCount: number;
}

export default WatchOrder;
