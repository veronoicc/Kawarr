import React from 'react';
import Icon from 'Components/Icon';
import { icons, kinds } from 'Helpers/Props';
import padNumber from 'Utilities/Number/padNumber';
import translate from 'Utilities/String/translate';
import styles from './EpisodeNumber.module.css';

export interface EpisodeNumberProps {
  seasonNumber: number;
  episodeNumber: number;
  absoluteEpisodeNumber?: number;
  showSeasonNumber?: boolean;
}

function EpisodeNumber(props: EpisodeNumberProps) {
  const {
    seasonNumber,
    episodeNumber,
    absoluteEpisodeNumber,
    showSeasonNumber = false,
  } = props;

  return (
    <span className={styles.episodeNumber}>
      <span>
        {showSeasonNumber && seasonNumber != null && (
          <>
            {seasonNumber}
            <span className={styles.separator}>x</span>
          </>
        )}

        {showSeasonNumber ? padNumber(episodeNumber, 2) : episodeNumber}

        {!!absoluteEpisodeNumber && (
          <span className={styles.absoluteEpisodeNumber}>
            ({absoluteEpisodeNumber})
          </span>
        )}
      </span>

      {absoluteEpisodeNumber || seasonNumber === 0 ? null : (
        <Icon
          titleWrapperClassName={styles.warning}
          name={icons.WARNING}
          kind={kinds.WARNING}
          title={translate('EpisodeMissingAbsoluteNumber')}
        />
      )}
    </span>
  );
}

export default EpisodeNumber;
