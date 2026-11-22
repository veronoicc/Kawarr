import { EnhancedSelectInputValue } from 'Components/Form/Select/EnhancedSelectInput';
import translate from 'Utilities/String/translate';

const monitorNewEntriesOptions: EnhancedSelectInputValue<string>[] = [
  {
    key: 'none',
    get value() {
      return translate('MonitorNewEntriesNone');
    },
  },
  {
    key: 'newCoursOnly',
    get value() {
      return translate('MonitorNewEntriesNewCoursOnly');
    },
  },
  {
    key: 'mainStory',
    get value() {
      return translate('MonitorNewEntriesMainStory');
    },
  },
  {
    key: 'everything',
    get value() {
      return translate('MonitorNewEntriesEverything');
    },
  },
];

export default monitorNewEntriesOptions;
