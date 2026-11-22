import React, { useCallback, useEffect, useRef, useState } from 'react';
import { useAppDimension } from 'App/appStore';
import Icon from 'Components/Icon';
import Label from 'Components/Label';
import IconButton from 'Components/Link/IconButton';
import Link from 'Components/Link/Link';
import MonitorToggleButton from 'Components/MonitorToggleButton';
import Table from 'Components/Table/Table';
import TableBody from 'Components/Table/TableBody';
import { AniDbEpisodeType } from 'Episode/Episode';
import {
  setEpisodeOptions,
  setEpisodeSort,
  useEpisodeOptions,
} from 'Episode/episodeOptionsStore';
import { getQueryKey, useToggleEpisodesMonitored } from 'Episode/useEpisode';
import { useEpisodeTypeEpisodes } from 'Episode/useEpisodes';
import { icons } from 'Helpers/Props';
import { SortDirection } from 'Helpers/Props/sortDirections';
import SeasonInteractiveSearchModal from 'Series/Search/SeasonInteractiveSearchModal';
import { useSingleSeries } from 'Series/useSeries';
import { TableOptionsChangePayload } from 'typings/Table';
import translate from 'Utilities/String/translate';
import getToggledRange from 'Utilities/Table/getToggledRange';
import EpisodeRow from './EpisodeRow';
import styles from './SeriesDetailsSeason.module.css';

export const EPISODE_TYPE_ORDER: AniDbEpisodeType[] = [
  'regular',
  'special',
  'credit',
  'trailer',
  'parody',
  'other',
];

const SECTION_TITLE_KEYS: Record<AniDbEpisodeType, string> = {
  regular: 'EpisodeTypeRegular',
  special: 'EpisodeTypeSpecial',
  credit: 'EpisodeTypeCredit',
  trailer: 'EpisodeTypeTrailer',
  parody: 'EpisodeTypeParody',
  other: 'EpisodeTypeOther',
};

interface SeriesDetailsEpisodeSectionProps {
  seriesId: number;
  type: AniDbEpisodeType;
  isExpanded?: boolean;
  onExpandPress: (sectionKey: number, isExpanded: boolean) => void;
}

// Entries are addressed by AniDB episode type (episodes, specials, credits, ...), not by season.
function SeriesDetailsEpisodeSection({
  seriesId,
  type,
  isExpanded,
  onExpandPress,
}: SeriesDetailsEpisodeSectionProps) {
  const sectionKey = EPISODE_TYPE_ORDER.indexOf(type) + 1;
  const { monitored: seriesMonitored } = useSingleSeries(seriesId)!;
  const { data: items } = useEpisodeTypeEpisodes(seriesId, type);
  const { columns, sortKey, sortDirection } = useEpisodeOptions();
  const isSmallScreen = useAppDimension('isSmallScreen');

  const { toggleEpisodesMonitored, isToggling, togglingEpisodeIds } =
    useToggleEpisodesMonitored(getQueryKey('episodes')!);

  const [isInteractiveSearchOpen, setIsInteractiveSearchOpen] = useState(false);
  const lastToggledEpisode = useRef<number | null>(null);
  const hasSetInitialExpand = useRef(false);

  const title = translate(SECTION_TITLE_KEYS[type]);
  const monitored = items.some((item) => item.monitored);
  const episodeFileCount = items.filter((item) => item.episodeFileId).length;

  const showEpisodesLabel = translate('ShowEpisodesForSection', { title });
  const hideEpisodesLabel = translate('HideEpisodesForSection', { title });

  const handleMonitorSectionPress = useCallback(
    (value: boolean) => {
      toggleEpisodesMonitored({
        episodeIds: items.map((item) => item.id),
        monitored: value,
      });
    },
    [items, toggleEpisodesMonitored]
  );

  const handleExpandPress = useCallback(() => {
    onExpandPress(sectionKey, !isExpanded);
  }, [sectionKey, isExpanded, onExpandPress]);

  const handleMonitorEpisodePress = useCallback(
    (
      episodeId: number,
      value: boolean,
      { shiftKey }: { shiftKey: boolean }
    ) => {
      const lastToggled = lastToggledEpisode.current;
      const episodeIds = new Set([episodeId]);

      if (shiftKey && lastToggled) {
        const { lower, upper } = getToggledRange(items, episodeId, lastToggled);

        for (let i = lower; i < upper; i++) {
          episodeIds.add(items[i].id);
        }
      }

      lastToggledEpisode.current = episodeId;

      toggleEpisodesMonitored({
        episodeIds: Array.from(episodeIds),
        monitored: value,
      });
    },
    [items, toggleEpisodesMonitored]
  );

  const handleInteractiveSearchPress = useCallback(() => {
    setIsInteractiveSearchOpen(true);
  }, []);

  const handleInteractiveSearchClose = useCallback(() => {
    setIsInteractiveSearchOpen(false);
  }, []);

  const handleSortPress = useCallback(
    (key: string, direction?: SortDirection) => {
      setEpisodeSort({ sortKey: key, sortDirection: direction });
    },
    []
  );

  const handleTableOptionChange = useCallback(
    (payload: TableOptionsChangePayload) => {
      setEpisodeOptions(payload);
    },
    []
  );

  // Only the regular episodes start expanded; extras stay collapsed until asked for.
  useEffect(() => {
    if (hasSetInitialExpand.current || items.length === 0) {
      return;
    }

    hasSetInitialExpand.current = true;
    onExpandPress(sectionKey, type === 'regular');
  }, [items.length, sectionKey, type, onExpandPress]);

  return (
    <div className={styles.season} data-episode-type={type}>
      <div className={styles.header}>
        <div className={styles.left}>
          <MonitorToggleButton
            monitored={monitored}
            isDisabled={!seriesMonitored && !monitored}
            isSaving={isToggling}
            size={24}
            onPress={handleMonitorSectionPress}
          />

          <div className={styles.seasonInfo}>
            <div className={styles.seasonNumber}>{title}</div>
          </div>

          <div className={styles.seasonStats}>
            <Label className={styles.seasonStatsLabel} size="large">
              {episodeFileCount} / {items.length}
            </Label>
          </div>
        </div>

        <Link
          className={styles.expandButton}
          aria-label={isExpanded ? hideEpisodesLabel : showEpisodesLabel}
          onPress={handleExpandPress}
        >
          <Icon
            className={styles.expandButtonIcon}
            name={isExpanded ? icons.COLLAPSE : icons.EXPAND}
            title={isExpanded ? hideEpisodesLabel : showEpisodesLabel}
            size={24}
          />
          {isSmallScreen ? null : <span>&nbsp;</span>}
        </Link>

        {type === 'regular' ? (
          <div className={styles.actions}>
            <IconButton
              className={styles.actionButton}
              name={icons.INTERACTIVE}
              title={translate('InteractiveSearch')}
              aria-label={translate('InteractiveSearch')}
              size={20}
              isDisabled={!items.length}
              onPress={handleInteractiveSearchPress}
            />
          </div>
        ) : null}
      </div>

      {isExpanded ? (
        <div className={styles.episodes}>
          <Table
            columns={columns}
            sortKey={sortKey}
            sortDirection={sortDirection}
            onSortPress={handleSortPress}
            onTableOptionChange={handleTableOptionChange}
          >
            <TableBody>
              {items.map((item) => (
                <EpisodeRow
                  key={item.id}
                  columns={columns}
                  {...item}
                  isSaving={isToggling && togglingEpisodeIds.includes(item.id)}
                  onMonitorEpisodePress={handleMonitorEpisodePress}
                />
              ))}
            </TableBody>
          </Table>

          <div className={styles.collapseButtonContainer}>
            <IconButton
              iconClassName={styles.collapseButtonIcon}
              name={icons.COLLAPSE}
              size={20}
              title={hideEpisodesLabel}
              aria-label={hideEpisodesLabel}
              onPress={handleExpandPress}
            />
          </div>
        </div>
      ) : null}

      {type === 'regular' ? (
        <SeasonInteractiveSearchModal
          isOpen={isInteractiveSearchOpen}
          episodeCount={items.length}
          seriesId={seriesId}
          seasonNumber={1}
          onModalClose={handleInteractiveSearchClose}
        />
      ) : null}
    </div>
  );
}

export default SeriesDetailsEpisodeSection;
