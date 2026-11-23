import React, { useCallback, useMemo, useState } from 'react';
import Alert from 'Components/Alert';
import LoadingIndicator from 'Components/Loading/LoadingIndicator';
import FilterMenu from 'Components/Menu/FilterMenu';
import PageContent from 'Components/Page/PageContent';
import PageContentBody from 'Components/Page/PageContentBody';
import PageToolbar from 'Components/Page/Toolbar/PageToolbar';
import PageToolbarSpacer from 'Components/Page/Toolbar/PageToolbarSpacer';
import ToolbarItem from 'Components/Page/Toolbar/ToolbarItem';
import { Filter } from 'Filters/Filter';
import { align, icons, kinds } from 'Helpers/Props';
import getErrorMessage from 'Utilities/Object/getErrorMessage';
import { getFormatLabel, getSeasonLabel } from 'Utilities/Series/animeLabels';
import translate from 'Utilities/String/translate';
import SeasonalPoster from './SeasonalPoster';
import { aniListFormatMap, AniListSeason, useSeasonal } from './useSeasonal';
import styles from './SeasonalPage.module.css';

const seasons: AniListSeason[] = ['WINTER', 'SPRING', 'SUMMER', 'FALL'];

// Client-side only; the filter objects carry no property filters.
const FILTERS: Filter[] = [
  { key: 'all', label: () => translate('All'), filters: [] },
  ...Object.entries(aniListFormatMap).map(([key, format]) => ({
    key,
    label: () => getFormatLabel(format),
    filters: [],
  })),
];

const MIN_YEAR = 1940;

function getCurrentSeason() {
  const now = new Date();

  return {
    season: seasons[Math.floor(now.getMonth() / 3)],
    year: now.getFullYear(),
  };
}

function SeasonalPage() {
  const [selection, setSelection] = useState(getCurrentSeason);
  const [selectedFilterKey, setSelectedFilterKey] = useState<string | number>(
    'all'
  );
  const { season, year } = selection;
  const { data, isFetching, error } = useSeasonal(season, year);

  const maxYear = new Date().getFullYear() + 2;

  const moveSeason = useCallback((delta: number) => {
    setSelection(({ season: s, year: y }) => {
      const next = y * 4 + seasons.indexOf(s) + delta;

      return { season: seasons[next % 4], year: Math.floor(next / 4) };
    });
  }, []);

  const handlePreviousPress = useCallback(() => moveSeason(-1), [moveSeason]);
  const handleNextPress = useCallback(() => moveSeason(1), [moveSeason]);
  const handleCurrentPress = useCallback(
    () => setSelection(getCurrentSeason()),
    []
  );

  const items = useMemo(
    () =>
      selectedFilterKey === 'all'
        ? data
        : data?.filter((item) => item.format === selectedFilterKey),
    [data, selectedFilterKey]
  );

  const seasonLabel = getSeasonLabel(
    season.toLowerCase() as Lowercase<AniListSeason>,
    year
  );

  return (
    <PageContent
      title={translate('SeasonalChartTitle', { season: seasonLabel })}
    >
      <PageToolbar>
        <ToolbarItem
          id="previous"
          groupId="left-a"
          label={translate('SeasonalPreviousSeason')}
          iconName={icons.PAGE_PREVIOUS}
          isDisabled={year <= MIN_YEAR && season === 'WINTER'}
          onPress={handlePreviousPress}
        />

        <ToolbarItem
          id="next"
          groupId="left-a"
          label={translate('SeasonalNextSeason')}
          iconName={icons.PAGE_NEXT}
          isDisabled={year >= maxYear && season === 'FALL'}
          onPress={handleNextPress}
        />

        <ToolbarItem
          id="current"
          groupId="left-b"
          label={translate('SeasonalCurrentSeason')}
          iconName={icons.CALENDAR}
          onPress={handleCurrentPress}
        />

        <PageToolbarSpacer />

        <ToolbarItem id="filter" pinned={true}>
          <FilterMenu
            alignMenu={align.RIGHT}
            selectedFilterKey={selectedFilterKey}
            filters={FILTERS}
            customFilters={[]}
            onFilterSelect={setSelectedFilterKey}
          />
        </ToolbarItem>
      </PageToolbar>

      <PageContentBody>
        <div className={styles.title} aria-live="polite" aria-atomic="true">
          {seasonLabel}
        </div>

        {isFetching && !data ? <LoadingIndicator /> : null}

        {error ? (
          <Alert kind={kinds.DANGER}>
            {getErrorMessage(error, translate('SeasonalLoadError'))}
          </Alert>
        ) : null}

        {!!data?.length && items && !items.length ? (
          <Alert kind={kinds.INFO}>{translate('NoMatchFound')}</Alert>
        ) : null}

        {data && !data.length ? (
          <Alert kind={kinds.INFO}>{translate('SeasonalNoResults')}</Alert>
        ) : null}

        {items?.length ? (
          <div className={styles.grid}>
            {items.map((item) => (
              <SeasonalPoster key={item.aniListId} item={item} />
            ))}
          </div>
        ) : null}
      </PageContentBody>
    </PageContent>
  );
}

export default SeasonalPage;
