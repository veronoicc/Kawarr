import classNames from 'classnames';
import React, { useCallback, useEffect, useRef } from 'react';
import IconButton from 'Components/Link/IconButton';
import Link from 'Components/Link/Link';
import { icons } from 'Helpers/Props';
import useExistingSeries from 'Series/useExistingSeries';
import { getAniDbUrl } from 'Utilities/Series/animeLabels';
import translate from 'Utilities/String/translate';
import ImportSeriesTitle from './ImportSeriesTitle';
import styles from './ImportSeriesSearchResult.module.css';

interface ImportSeriesSearchResultProps {
  id: string;
  aniDbId: number;
  title: string;
  year: number;
  isHighlighted: boolean;
  onPress: (aniDbId: number) => void;
}

function ImportSeriesSearchResult({
  id,
  aniDbId,
  title,
  year,
  isHighlighted,
  onPress,
}: ImportSeriesSearchResultProps) {
  const existingSeries = useExistingSeries(aniDbId);

  const rowRef = useRef<HTMLDivElement>(null);

  useEffect(() => {
    if (isHighlighted) {
      rowRef.current?.scrollIntoView({ block: 'nearest' });
    }
  }, [isHighlighted]);

  const handlePress = useCallback(() => {
    onPress(aniDbId);
  }, [aniDbId, onPress]);

  return (
    <div
      ref={rowRef}
      className={classNames(
        styles.container,
        isHighlighted ? styles.highlighted : undefined
      )}
      role="row"
      id={id}
      aria-selected={isHighlighted}
    >
      <div className={styles.seriesCell} role="gridcell">
        <Link className={styles.series} onPress={handlePress}>
          <ImportSeriesTitle
            title={title}
            year={year}
            isExistingSeries={!!existingSeries}
          />
        </Link>
      </div>

      <div className={styles.tvdbLinkCell} role="gridcell">
        <IconButton
          className={styles.tvdbLink}
          iconClassName={styles.tvdbLinkIcon}
          name={icons.EXTERNAL_LINK}
          size={16}
          to={getAniDbUrl(aniDbId)}
          title={translate('ViewSeriesOnAniDb', { title })}
          aria-label={translate('ViewSeriesOnAniDb', { title })}
        />
      </div>
    </div>
  );
}

export default ImportSeriesSearchResult;
