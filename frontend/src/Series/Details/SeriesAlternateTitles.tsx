import React, { useMemo } from 'react';
import { AlternateTitle } from 'Series/Series';
import styles from './SeriesAlternateTitles.module.css';

interface SeriesAlternateTitlesProps {
  alternateTitles: AlternateTitle[];
}

// AniDB repeats the same title across languages/types, so the title alone is not a unique key.
const getKey = ({ title, language, type }: AlternateTitle) =>
  `${language ?? ''}|${type ?? ''}|${title}`;

function SeriesAlternateTitles({
  alternateTitles,
}: SeriesAlternateTitlesProps) {
  const uniqueTitles = useMemo(
    () =>
      Array.from(new Map(alternateTitles.map((t) => [getKey(t), t])).values()),
    [alternateTitles]
  );

  return (
    <ul>
      {uniqueTitles.map((alternateTitle) => {
        return (
          <li key={getKey(alternateTitle)} className={styles.alternateTitle}>
            {alternateTitle.title}
            {alternateTitle.language ? (
              <span className={styles.comment}> {alternateTitle.language}</span>
            ) : null}
          </li>
        );
      })}
    </ul>
  );
}

export default SeriesAlternateTitles;
