import useApiQuery from 'Helpers/Hooks/useApiQuery';
import { AnimeFormat } from 'Series/Series';

export type AniListSeason = 'WINTER' | 'SPRING' | 'SUMMER' | 'FALL';

export interface SeasonalItem {
  aniListId: number;
  malId?: number;
  aniDbId?: number;
  titleRomaji?: string;
  titleEnglish?: string;
  titleNative?: string;
  format?: string;
  episodes?: number;
  studio?: string;
  startDate?: string;
  nextAiringUtc?: string;
  nextAiringEpisode?: number;
  coverImage?: string;
  genres: string[];
  inLibrary: boolean;
  seriesId?: number;
  titleSlug?: string;
}

export const aniListFormatMap: Record<string, AnimeFormat> = {
  TV: 'tvSeries',
  TV_SHORT: 'tvShort',
  ONA: 'ona',
  OVA: 'ova',
  MOVIE: 'movie',
  SPECIAL: 'tvSpecial',
};

export const useSeasonal = (season: AniListSeason, year: number) => {
  return useApiQuery<SeasonalItem[]>({
    path: '/seasonal',
    queryParams: { season, year },
    queryOptions: { staleTime: 5 * 60 * 1000 },
  });
};
