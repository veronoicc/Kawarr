import React, { useCallback } from 'react';
import {
  TitleLanguage,
  useSaveUiSettings,
  useUiSettingsValues,
} from 'Settings/UI/useUiSettings';
import translate from 'Utilities/String/translate';
import styles from './TitleLanguageToggle.module.css';

const NEXT: Record<TitleLanguage, TitleLanguage> = {
  romaji: 'english',
  english: 'native',
  native: 'romaji',
};

const LABEL_KEYS: Record<TitleLanguage, string> = {
  romaji: 'TitleLanguageRomaji',
  english: 'TitleLanguageEnglish',
  native: 'TitleLanguageNative',
};

function TitleLanguageToggle() {
  const { titleLanguage } = useUiSettingsValues();
  const saveUiSettings = useSaveUiSettings();

  const handlePress = useCallback(() => {
    saveUiSettings({ titleLanguage: NEXT[titleLanguage] });
  }, [titleLanguage, saveUiSettings]);

  return (
    <button
      type="button"
      className={styles.toggle}
      title={translate('TitleLanguageToggleHelpText')}
      aria-label={translate('TitleLanguage')}
      onClick={handlePress}
    >
      {translate(LABEL_KEYS[titleLanguage])}
    </button>
  );
}

export default TitleLanguageToggle;
