import { EnhancedSelectInputValue } from 'Components/Form/Select/EnhancedSelectInput';
import translate from 'Utilities/String/translate';
import { WatchedHandling } from './useImportLists';

const watchedHandlingOptions: EnhancedSelectInputValue<WatchedHandling>[] = [
  {
    key: 'none',
    get value() {
      return translate('WatchedHandlingNone');
    },
    get hint() {
      return translate('WatchedHandlingNoneHint');
    },
  },
  {
    key: 'unmonitor',
    get value() {
      return translate('WatchedHandlingUnmonitor');
    },
    get hint() {
      return translate('WatchedHandlingUnmonitorHint');
    },
  },
  {
    key: 'deleteFiles',
    get value() {
      return translate('WatchedHandlingDeleteFiles');
    },
    get hint() {
      return translate('WatchedHandlingDeleteFilesHint');
    },
  },
  {
    key: 'deleteFilesAndSeries',
    get value() {
      return translate('WatchedHandlingDeleteFilesAndSeries');
    },
    get hint() {
      return translate('WatchedHandlingDeleteFilesAndSeriesHint');
    },
  },
];

export default watchedHandlingOptions;
