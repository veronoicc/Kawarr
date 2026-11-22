import { EnhancedSelectInputValue } from 'Components/Form/Select/EnhancedSelectInput';
import translate from 'Utilities/String/translate';

const audioPreferenceOptions: EnhancedSelectInputValue<string>[] = [
  {
    key: 'default',
    get value() {
      return translate('AudioPreferenceDefault');
    },
  },
  {
    key: 'original',
    get value() {
      return translate('AudioPreferenceOriginal');
    },
  },
  {
    key: 'dub',
    get value() {
      return translate('AudioPreferenceDub');
    },
  },
  {
    key: 'dualAudio',
    get value() {
      return translate('AudioPreferenceDualAudio');
    },
  },
];

export default audioPreferenceOptions;
