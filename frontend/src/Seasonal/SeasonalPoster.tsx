import React from 'react';
import Label from 'Components/Label';
import Link from 'Components/Link/Link';
import { kinds } from 'Helpers/Props';
import styles from 'Series/Index/Posters/SeriesIndexPoster.module.css';
import SeriesPoster from 'Series/SeriesPoster';
import { getFormatLabel } from 'Utilities/Series/animeLabels';
import translate from 'Utilities/String/translate';
import { aniListFormatMap, SeasonalItem } from './useSeasonal';

interface SeasonalPosterProps {
  item: SeasonalItem;
}

function SeasonalPoster({ item }: SeasonalPosterProps) {
  const { aniDbId, inLibrary, seriesId, coverImage, studio, format, episodes } =
    item;
  const title = item.titleRomaji || item.titleEnglish || item.titleNative || '';
  let link: string | undefined = undefined;

  if (inLibrary) {
    link = `/series/${seriesId}`;
  } else if (aniDbId) {
    link = `/add/new?term=${encodeURIComponent(`anidb:${aniDbId}`)}`;
  }

  const meta = [
    format && aniListFormatMap[format]
      ? getFormatLabel(aniListFormatMap[format])
      : null,
    episodes ? `${episodes} ${translate('Episodes')}` : null,
    studio,
  ].filter(Boolean);

  const images = coverImage
    ? [{ coverType: 'poster' as const, url: coverImage, remoteUrl: coverImage }]
    : [];

  return (
    <div className={styles.content}>
      <div className={styles.posterContainer} title={title}>
        <Link
          className={styles.link}
          style={{ width: 250, height: 368 }}
          to={link}
          title={link ? undefined : translate('SeasonalNoAniDbMapping')}
        >
          <SeriesPoster
            style={{ width: 250, height: 368 }}
            images={images}
            size={250}
            lazy={false}
            overflow={true}
            title={title}
          />
        </Link>
      </div>

      <div className={styles.title}>{title}</div>
      <div className={styles.meta}>{meta.join(' · ')}</div>

      {inLibrary ? (
        <div>
          <Label kind={kinds.SUCCESS}>{translate('InLibrary')}</Label>
        </div>
      ) : null}
    </div>
  );
}

export default SeasonalPoster;
