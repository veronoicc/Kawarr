import React, { useCallback, useMemo, useState } from 'react';
import Alert from 'Components/Alert';
import SelectInput from 'Components/Form/SelectInput';
import LoadingIndicator from 'Components/Loading/LoadingIndicator';
import PageContent from 'Components/Page/PageContent';
import PageContentBody from 'Components/Page/PageContentBody';
import PageToolbar from 'Components/Page/Toolbar/PageToolbar';
import PageToolbarSpacer from 'Components/Page/Toolbar/PageToolbarSpacer';
import { kinds } from 'Helpers/Props';
import { InputChanged } from 'typings/inputs';
import getErrorMessage from 'Utilities/Object/getErrorMessage';
import translate from 'Utilities/String/translate';
import SeasonalPoster from './SeasonalPoster';
import { AniListSeason, useSeasonal } from './useSeasonal';
import styles from './SeasonalPage.module.css';

const seasons: { key: AniListSeason; label: () => string }[] = [
  { key: 'WINTER', label: () => translate('AnimeSeasonWinter') },
  { key: 'SPRING', label: () => translate('AnimeSeasonSpring') },
  { key: 'SUMMER', label: () => translate('AnimeSeasonSummer') },
  { key: 'FALL', label: () => translate('AnimeSeasonFall') },
];

function getCurrentSeason(): { season: AniListSeason; year: number } {
  const now = new Date();

  return {
    season: seasons[Math.floor(now.getMonth() / 3)].key,
    year: now.getFullYear(),
  };
}

function SeasonalPage() {
  const [selection, setSelection] = useState(getCurrentSeason);
  const { season, year } = selection;
  const { data, isFetching, error } = useSeasonal(season, year);

  const seasonValues = useMemo(
    () => seasons.map(({ key, label }) => ({ key, value: label })),
    []
  );

  const yearValues = useMemo(() => {
    const current = new Date().getFullYear();

    return Array.from({ length: current + 2 - 1990 }, (_, i) => {
      const value = current + 1 - i;

      return { key: value, value: String(value) };
    });
  }, []);

  const handleSeasonChange = useCallback(
    ({ value }: InputChanged<string>) =>
      setSelection((s) => ({ ...s, season: value as AniListSeason })),
    []
  );

  const handleYearChange = useCallback(
    ({ value }: InputChanged<string>) =>
      setSelection((s) => ({ ...s, year: Number(value) })),
    []
  );

  return (
    <PageContent title={translate('SeasonalChart')}>
      <PageToolbar>
        <div className={styles.selects}>
          <SelectInput
            className={styles.select}
            name="season"
            value={season}
            values={seasonValues}
            onChange={handleSeasonChange}
          />

          <SelectInput
            className={styles.select}
            name="year"
            value={year}
            values={yearValues}
            onChange={handleYearChange}
          />
        </div>

        <PageToolbarSpacer />
      </PageToolbar>

      <PageContentBody>
        {isFetching && !data ? <LoadingIndicator /> : null}

        {error ? (
          <Alert kind={kinds.DANGER}>
            {getErrorMessage(error, translate('SeasonalLoadError'))}
          </Alert>
        ) : null}

        {data && !data.length ? (
          <Alert kind={kinds.INFO}>{translate('SeasonalNoResults')}</Alert>
        ) : null}

        {data?.length ? (
          <div className={styles.grid}>
            {data.map((item) => (
              <SeasonalPoster key={item.aniListId} item={item} />
            ))}
          </div>
        ) : null}
      </PageContentBody>
    </PageContent>
  );
}

export default SeasonalPage;
