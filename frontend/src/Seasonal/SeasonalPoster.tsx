import React from 'react';
import Label from 'Components/Label';
import Link from 'Components/Link/Link';
import { kinds } from 'Helpers/Props';
import styles from 'Series/Index/Posters/SeriesIndexPoster.module.css';
import SeriesPoster from 'Series/SeriesPoster';
import { getFormatLabel } from 'Utilities/Series/animeLabels';
import getSeriesPath from 'Utilities/Series/getSeriesPath';
import translate from 'Utilities/String/translate';
import { aniListFormatMap, SeasonalItem } from './useSeasonal';
import pageStyles from './SeasonalPage.module.css';

interface SeasonalPosterProps {
  item: SeasonalItem;
}

function getLink({ inLibrary, seriesId, titleSlug, aniDbId }: SeasonalItem) {
  if (inLibrary && seriesId && titleSlug) {
    return getSeriesPath({ id: seriesId, titleSlug });
  }

  // Same add flow the franchise graph uses.
  return aniDbId
    ? `/add/new?term=${encodeURIComponent(`anidb:${aniDbId}`)}`
    : undefined;
}

function SeasonalPoster({ item }: SeasonalPosterProps) {
  const { aniDbId, inLibrary, coverImage, studio, format, episodes } = item;
  const title = item.titleRomaji || item.titleEnglish || item.titleNative || '';
  const link = getLink(item);
  const notMapped = translate('SeasonalAddNotMapped');

  const meta = [
    format && aniListFormatMap[format]
      ? getFormatLabel(aniListFormatMap[format])
      : null,
    episodes ? translate('SeasonalEpisodeCount', { episodes }) : null,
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
          isDisabled={!link}
          title={link ? undefined : notMapped}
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

      <div className={pageStyles.actions}>
        {inLibrary ? (
          <Label kind={kinds.SUCCESS}>{translate('InLibrary')}</Label>
        ) : (
          <Link
            to={link}
            isDisabled={!aniDbId}
            title={aniDbId ? undefined : notMapped}
          >
            <Label kind={aniDbId ? kinds.PRIMARY : kinds.DISABLED}>
              {translate('Add')}
            </Label>
          </Link>
        )}
      </div>
    </div>
  );
}

export default SeasonalPoster;
