import { EnhancedSelectInputValue } from 'Components/Form/Select/EnhancedSelectInput';
import translate from 'Utilities/String/translate';

const titleLanguageOptions: EnhancedSelectInputValue<string>[] = [
  {
    key: 'romaji',
    get value() {
      return translate('TitleLanguageRomaji');
    },
  },
  {
    key: 'english',
    get value() {
      return translate('TitleLanguageEnglish');
    },
  },
  {
    key: 'native',
    get value() {
      return translate('TitleLanguageNative');
    },
  },
];

export default titleLanguageOptions;
