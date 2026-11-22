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

const LABELS: Record<TitleLanguage, string> = {
  romaji: 'Rōmaji',
  english: 'English',
  native: '日本語',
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
      {LABELS[titleLanguage]}
    </button>
  );
}

export default TitleLanguageToggle;
