import React, { useCallback } from 'react';
import Icon from 'Components/Icon';
import Menu from 'Components/Menu/Menu';
import MenuButton from 'Components/Menu/MenuButton';
import MenuContent from 'Components/Menu/MenuContent';
import SelectedMenuItem from 'Components/Menu/SelectedMenuItem';
import { align, icons } from 'Helpers/Props';
import {
  TitleLanguage,
  useSaveUiSettings,
  useUiSettingsValues,
} from 'Settings/UI/useUiSettings';
import translate from 'Utilities/String/translate';
import styles from './TitleLanguageToggle.module.css';

const OPTIONS: { value: TitleLanguage; key: string }[] = [
  { value: 'romaji', key: 'TitleLanguageRomaji' },
  { value: 'english', key: 'TitleLanguageEnglish' },
  { value: 'native', key: 'TitleLanguageNative' },
];

function TitleLanguageToggle() {
  const { titleLanguage } = useUiSettingsValues();
  const saveUiSettings = useSaveUiSettings();

  const handlePress = useCallback(
    (name: string) => {
      saveUiSettings({ titleLanguage: name as TitleLanguage });
    },
    [saveUiSettings]
  );

  return (
    <div>
      <Menu alignMenu={align.RIGHT}>
        <MenuButton
          className={styles.menuButton}
          aria-label={translate('TitleLanguage')}
        >
          <Icon
            name={icons.LANGUAGE}
            title={translate('TitleLanguage')}
            titleWrapperClassName={styles.menuButtonIcon}
          />
        </MenuButton>

        <MenuContent>
          {OPTIONS.map(({ value, key }) => (
            <SelectedMenuItem
              key={value}
              name={value}
              isSelected={titleLanguage === value}
              onPress={handlePress}
            >
              {translate(key)}
            </SelectedMenuItem>
          ))}
        </MenuContent>
      </Menu>
    </div>
  );
}

export default TitleLanguageToggle;
