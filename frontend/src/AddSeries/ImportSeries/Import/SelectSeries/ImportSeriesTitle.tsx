import React from 'react';
import Label from 'Components/Label';
import { kinds } from 'Helpers/Props';
import translate from 'Utilities/String/translate';
import styles from './ImportSeriesTitle.module.css';

interface ImportSeriesTitleProps {
  title: string;
  year: number;
  isExistingSeries: boolean;
}

function ImportSeriesTitle({
  title,
  year,
  isExistingSeries,
}: ImportSeriesTitleProps) {
  return (
    <div className={styles.titleContainer}>
      <div className={styles.title}>{title}</div>

      {year > 0 && !title.includes(String(year)) ? (
        <span className={styles.year}>({year})</span>
      ) : null}

      {isExistingSeries ? (
        <Label kind={kinds.WARNING}>{translate('Existing')}</Label>
      ) : null}
    </div>
  );
}

export default ImportSeriesTitle;
