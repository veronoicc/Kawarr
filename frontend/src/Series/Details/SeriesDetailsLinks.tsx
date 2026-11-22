import React, { useMemo } from 'react';
import ClipboardButton from 'Components/Link/ClipboardButton';
import Link from 'Components/Link/Link';
import { kinds, sizes } from 'Helpers/Props';
import Series from 'Series/Series';
import { getAniDbUrl } from 'Utilities/Series/animeLabels';
import translate from 'Utilities/String/translate';
import styles from './SeriesDetailsLinks.module.css';

type SeriesDetailsLinksProps = Pick<
  Series,
  'aniDbId' | 'aniListIds' | 'malIds' | 'tvdbId' | 'imdbId' | 'tmdbId'
>;

interface SeriesDetailsLink {
  externalId?: string | number;
  name: string;
  url: string;
}

function SeriesDetailsLinks(props: SeriesDetailsLinksProps) {
  const { aniDbId, aniListIds, malIds, tvdbId, imdbId, tmdbId } = props;
  const aniListId = aniListIds?.[0];
  const malId = malIds?.[0];

  const links = useMemo(() => {
    const validLinks: SeriesDetailsLink[] = [];

    if (aniDbId) {
      validLinks.push({
        externalId: aniDbId,
        name: 'AniDB',
        url: getAniDbUrl(aniDbId),
      });
    }

    if (aniListId) {
      validLinks.push({
        externalId: aniListId,
        name: 'AniList',
        url: `https://anilist.co/anime/${aniListId}`,
      });
    }

    if (malId) {
      validLinks.push({
        externalId: malId,
        name: 'MyAnimeList',
        url: `https://myanimelist.net/anime/${malId}`,
      });
    }

    if (tvdbId) {
      validLinks.push({
        externalId: tvdbId,
        name: 'TheTVDB',
        url: `https://www.thetvdb.com/?tab=series&id=${tvdbId}`,
      });
    }

    if (imdbId) {
      validLinks.push({
        externalId: imdbId,
        name: 'IMDb',
        url: `https://imdb.com/title/${imdbId}/`,
      });
    }

    if (tmdbId) {
      validLinks.push({
        externalId: tmdbId,
        name: 'TMDB',
        url: `https://www.themoviedb.org/tv/${tmdbId}`,
      });
    }

    return validLinks.sort(
      (a, b) => Number(!a.externalId) - Number(!b.externalId)
    );
  }, [aniDbId, aniListId, malId, tvdbId, imdbId, tmdbId]);

  return (
    <div className={styles.links}>
      {links.map((link) => (
        <div key={link.name} className={styles.linkBlock}>
          <Link className={styles.link} to={link.url}>
            {link.name}
          </Link>

          {link.externalId ? (
            <ClipboardButton
              className={styles.copyButton}
              value={`${link.externalId}`}
              title={translate('CopyToClipboard')}
              kind={kinds.DEFAULT}
              size={sizes.SMALL}
              label={link.externalId}
            />
          ) : null}
        </div>
      ))}
    </div>
  );
}

export default SeriesDetailsLinks;
