import { TitleLanguage, useUiSettingsValues } from './useUiSettings';

interface Titled {
  title: string;
  titleRomaji?: string;
  titleEnglish?: string;
  titleNative?: string;
}

// Mirrors the server fallback: preferred language first, then the other readable titles.
export const pickTitle = (item: Titled, language: TitleLanguage) => {
  const byLanguage: Record<TitleLanguage, (string | undefined)[]> = {
    romaji: [item.titleRomaji, item.titleEnglish],
    english: [item.titleEnglish, item.titleRomaji],
    native: [item.titleNative, item.titleEnglish, item.titleRomaji],
  };

  return byLanguage[language].find((title) => !!title) ?? item.title;
};

export const useTitleLanguage = () => {
  const { titleLanguage } = useUiSettingsValues();

  return titleLanguage;
};
