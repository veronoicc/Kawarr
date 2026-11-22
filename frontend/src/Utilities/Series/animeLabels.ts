import { AnimeFormat, AnimeSeason } from 'Series/Series';
import translate from 'Utilities/String/translate';

const capitalize = (value: string) =>
  value.charAt(0).toUpperCase() + value.slice(1);

export const getFormatLabel = (format: AnimeFormat) =>
  translate(`AnimeFormat${capitalize(format)}`);

export const getSeasonLabel = (season: AnimeSeason, year?: number) => {
  if (season === 'unknown') {
    return year ? String(year) : '';
  }

  return [translate(`AnimeSeason${capitalize(season)}`), year]
    .filter(Boolean)
    .join(' ');
};

// AniList source enum (LIGHT_NOVEL, VIDEO_GAME, ...) -> SourceMaterialLightNovel, SourceMaterialVideoGame, ...
export const getSourceMaterialLabel = (source: string) =>
  translate(
    `SourceMaterial${source
      .split('_')
      .map((part) => capitalize(part.toLowerCase()))
      .join('')}`
  );

export const getAniDbUrl = (aniDbId: number) =>
  `https://anidb.net/anime/${aniDbId}`;
