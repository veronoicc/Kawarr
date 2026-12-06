import React, {
  useCallback,
  useContext,
  useEffect,
  useRef,
  useState,
} from 'react';
import { useAppDimension } from 'App/appStore';
import CommandNames from 'Commands/CommandNames';
import { useCommands, useExecuteCommand } from 'Commands/useCommands';
import Icon from 'Components/Icon';
import Label from 'Components/Label';
import IconButton from 'Components/Link/IconButton';
import Link from 'Components/Link/Link';
import SpinnerIconButton from 'Components/Link/SpinnerIconButton';
import Menu from 'Components/Menu/Menu';
import MenuButton from 'Components/Menu/MenuButton';
import MenuContent from 'Components/Menu/MenuContent';
import MenuItem from 'Components/Menu/MenuItem';
import MonitorToggleButton from 'Components/MonitorToggleButton';
import SpinnerIcon from 'Components/SpinnerIcon';
import Table from 'Components/Table/Table';
import TableBody from 'Components/Table/TableBody';
import Popover from 'Components/Tooltip/Popover';
import { AniDbEpisodeType } from 'Episode/Episode';
import {
  setEpisodeOptions,
  setEpisodeSort,
  useEpisodeOptions,
} from 'Episode/episodeOptionsStore';
import hasEpisodeAired from 'Episode/hasEpisodeAired';
import { getQueryKey, useToggleEpisodesMonitored } from 'Episode/useEpisode';
import { useEpisodeTypeEpisodes } from 'Episode/useEpisodes';
import { EpisodeFileContext } from 'EpisodeFile/EpisodeFileProvider';
import { align, icons, tooltipPositions } from 'Helpers/Props';
import { SortDirection } from 'Helpers/Props/sortDirections';
import InteractiveImportModal from 'InteractiveImport/InteractiveImportModal';
import { manageEpisodesOptionsStore } from 'InteractiveImport/interactiveImportOptionsStore';
import OrganizePreviewModal from 'Organize/OrganizePreviewModal';
import SeriesHistoryModal from 'Series/History/SeriesHistoryModal';
import SeasonInteractiveSearchModal from 'Series/Search/SeasonInteractiveSearchModal';
import { useSingleSeries } from 'Series/useSeries';
import { TableOptionsChangePayload } from 'typings/Table';
import { findCommand, isCommandExecuting } from 'Utilities/Command';
import formatBytes from 'Utilities/Number/formatBytes';
import translate from 'Utilities/String/translate';
import getToggledRange from 'Utilities/Table/getToggledRange';
import EpisodeRow from './EpisodeRow';
import SeasonInfo from './SeasonInfo';
import SeasonProgressLabel from './SeasonProgressLabel';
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

function useIsSearching(seriesId: number, seasonNumber: number) {
  const { data: commands } = useCommands();

  return isCommandExecuting(
    findCommand(commands, {
      name: CommandNames.SeasonSearch,
      seriesId,
      seasonNumber,
    })
  );
}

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
  // Regular episodes are AniDB season 1, every other type is season 0.
  const seasonNumber = type === 'regular' ? 1 : 0;
  const executeCommand = useExecuteCommand();
  const { monitored: seriesMonitored, path } = useSingleSeries(seriesId)!;
  const { data: items } = useEpisodeTypeEpisodes(seriesId, type);
  const { columns, sortKey, sortDirection } = useEpisodeOptions();
  const isSmallScreen = useAppDimension('isSmallScreen');
  const isSearching = useIsSearching(seriesId, seasonNumber);

  const { toggleEpisodesMonitored, isToggling, togglingEpisodeIds } =
    useToggleEpisodesMonitored(getQueryKey('episodes')!);

  const [isInteractiveSearchOpen, setIsInteractiveSearchOpen] = useState(false);
  const [isOrganizeModalOpen, setIsOrganizeModalOpen] = useState(false);
  const [isManageEpisodesOpen, setIsManageEpisodesOpen] = useState(false);
  const [isHistoryModalOpen, setIsHistoryModalOpen] = useState(false);
  const lastToggledEpisode = useRef<number | null>(null);
  const hasSetInitialExpand = useRef(false);

  const title = translate(SECTION_TITLE_KEYS[type]);
  const monitored = items.some((item) => item.monitored);
  const episodeFileCount = items.filter((item) => item.episodeFileId).length;
  const monitoredEpisodeCount = items.filter((item) => item.monitored).length;
  const hasMonitoredEpisodes = monitoredEpisodeCount > 0;
  const totalEpisodeCount = items.length;
  // Upstream season semantics: has a file, or monitored and already aired.
  const series = useSingleSeries(seriesId)!;
  const episodeCount = items.filter(
    (item) =>
      item.episodeFileId ||
      (item.monitored && hasEpisodeAired(item, series.status))
  ).length;
  const episodeFiles = useContext(EpisodeFileContext);
  const seasonStatisticsSize =
    series.seasons.find((s) => s.seasonNumber === seasonNumber)?.statistics
      ?.sizeOnDisk ?? 0;
  const sizeOnDisk =
    type === 'regular' || !episodeFiles
      ? seasonStatisticsSize
      : episodeFiles
          .filter((file) =>
            items.some((item) => item.episodeFileId === file.id)
          )
          .reduce((total, file) => total + file.size, 0);

  const showEpisodesLabel = translate('ShowEpisodesForSection', { title });
  const hideEpisodesLabel = translate('HideEpisodesForSection', { title });
  const sectionActionsLabel = translate('SeasonActions', { season: title });
  const searchLabel = translate('SearchForMonitoredEpisodesInSeason', {
    season: title,
  });
  const noMonitoredEpisodesLabel = translate('NoMonitoredEpisodesInSeason', {
    season: title,
  });
  const interactiveSearchLabel = translate('InteractiveSearchForSeason', {
    season: title,
  });
  const previewRenameLabel = translate('PreviewRenameForSeason', {
    season: title,
  });
  const manageEpisodesLabel = translate('ManageEpisodeFilesForSeason', {
    season: title,
  });
  const historyLabel = translate('ViewHistoryForSeason', { season: title });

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

  const handleSearchPress = useCallback(() => {
    executeCommand({
      name: CommandNames.SeasonSearch,
      seriesId,
      seasonNumber,
    });
  }, [seriesId, seasonNumber, executeCommand]);

  const handleInteractiveSearchPress = useCallback(() => {
    setIsInteractiveSearchOpen(true);
  }, []);

  const handleInteractiveSearchClose = useCallback(() => {
    setIsInteractiveSearchOpen(false);
  }, []);

  const handleOrganizePress = useCallback(() => {
    setIsOrganizeModalOpen(true);
  }, []);

  const handleOrganizeModalClose = useCallback(() => {
    setIsOrganizeModalOpen(false);
  }, []);

  const handleManageEpisodesPress = useCallback(() => {
    setIsManageEpisodesOpen(true);
  }, []);

  const handleManageEpisodesModalClose = useCallback(() => {
    setIsManageEpisodesOpen(false);
  }, []);

  const handleHistoryPress = useCallback(() => {
    setIsHistoryModalOpen(true);
  }, []);

  const handleHistoryModalClose = useCallback(() => {
    setIsHistoryModalOpen(false);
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

  useEffect(() => {
    if (episodeFileCount === 0) {
      setIsOrganizeModalOpen(false);
      setIsManageEpisodesOpen(false);
    }
  }, [episodeFileCount]);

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
            <Popover
              className={styles.episodeCountTooltip}
              canFlip={true}
              anchor={
                <SeasonProgressLabel
                  className={styles.seasonStatsLabel}
                  seriesId={seriesId}
                  seasonNumber={seasonNumber}
                  monitored={monitored}
                  episodeCount={episodeCount}
                  episodeFileCount={episodeFileCount}
                  episodeIds={items.map((item) => item.id)}
                  episodeIdsWithFiles={items
                    .filter((item) => item.episodeFileId)
                    .map((item) => item.id)}
                />
              }
              title={translate('SeasonInformation')}
              body={
                <div>
                  <SeasonInfo
                    totalEpisodeCount={totalEpisodeCount}
                    monitoredEpisodeCount={monitoredEpisodeCount}
                    episodeFileCount={episodeFileCount}
                    sizeOnDisk={sizeOnDisk}
                  />
                </div>
              }
              position={tooltipPositions.BOTTOM}
            />

            {sizeOnDisk ? (
              <Label
                className={styles.seasonStatsLabel}
                kind="default"
                size="large"
              >
                {formatBytes(sizeOnDisk)}
              </Label>
            ) : null}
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

        {type === 'regular' && isSmallScreen ? (
          <Menu
            className={styles.actionsMenu}
            alignMenu={align.RIGHT}
            enforceMaxHeight={false}
          >
            <MenuButton
              className={styles.actionsMenuButton}
              aria-label={sectionActionsLabel}
            >
              <Icon name={icons.ACTIONS} size={22} />
            </MenuButton>

            <MenuContent className={styles.actionsMenuContent}>
              <MenuItem
                isDisabled={
                  isSearching || !hasMonitoredEpisodes || !seriesMonitored
                }
                aria-label={
                  hasMonitoredEpisodes && seriesMonitored
                    ? searchLabel
                    : noMonitoredEpisodesLabel
                }
                onPress={handleSearchPress}
              >
                <SpinnerIcon
                  className={styles.actionMenuIcon}
                  name={icons.SEARCH}
                  isSpinning={isSearching}
                />

                {translate('Search')}
              </MenuItem>

              <MenuItem
                isDisabled={!totalEpisodeCount}
                aria-label={interactiveSearchLabel}
                onPress={handleInteractiveSearchPress}
              >
                <Icon
                  className={styles.actionMenuIcon}
                  name={icons.INTERACTIVE}
                />

                {translate('InteractiveSearch')}
              </MenuItem>

              <MenuItem
                isDisabled={!episodeFileCount}
                aria-label={previewRenameLabel}
                onPress={handleOrganizePress}
              >
                <Icon className={styles.actionMenuIcon} name={icons.ORGANIZE} />

                {translate('PreviewRename')}
              </MenuItem>

              <MenuItem
                isDisabled={!episodeFileCount}
                aria-label={manageEpisodesLabel}
                onPress={handleManageEpisodesPress}
              >
                <Icon
                  className={styles.actionMenuIcon}
                  name={icons.EPISODE_FILE}
                />

                {translate('ManageEpisodes')}
              </MenuItem>

              <MenuItem
                isDisabled={!totalEpisodeCount}
                aria-label={historyLabel}
                onPress={handleHistoryPress}
              >
                <Icon className={styles.actionMenuIcon} name={icons.HISTORY} />

                {translate('History')}
              </MenuItem>
            </MenuContent>
          </Menu>
        ) : null}

        {type === 'regular' && !isSmallScreen ? (
          <div className={styles.actions}>
            <SpinnerIconButton
              className={styles.actionButton}
              name={icons.SEARCH}
              title={
                hasMonitoredEpisodes && seriesMonitored
                  ? searchLabel
                  : noMonitoredEpisodesLabel
              }
              aria-label={
                hasMonitoredEpisodes && seriesMonitored
                  ? searchLabel
                  : noMonitoredEpisodesLabel
              }
              size={20}
              isSpinning={isSearching}
              isDisabled={
                isSearching || !hasMonitoredEpisodes || !seriesMonitored
              }
              onPress={handleSearchPress}
            />

            <IconButton
              className={styles.actionButton}
              name={icons.INTERACTIVE}
              title={interactiveSearchLabel}
              aria-label={interactiveSearchLabel}
              size={20}
              isDisabled={!totalEpisodeCount}
              onPress={handleInteractiveSearchPress}
            />

            <IconButton
              className={styles.actionButton}
              name={icons.ORGANIZE}
              title={previewRenameLabel}
              aria-label={previewRenameLabel}
              size={20}
              isDisabled={!episodeFileCount}
              onPress={handleOrganizePress}
            />

            <IconButton
              className={styles.actionButton}
              name={icons.EPISODE_FILE}
              title={manageEpisodesLabel}
              aria-label={manageEpisodesLabel}
              size={20}
              isDisabled={!episodeFileCount}
              onPress={handleManageEpisodesPress}
            />

            <IconButton
              className={styles.actionButton}
              name={icons.HISTORY}
              title={historyLabel}
              aria-label={historyLabel}
              size={20}
              isDisabled={!totalEpisodeCount}
              onPress={handleHistoryPress}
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
        <>
          <OrganizePreviewModal
            isOpen={isOrganizeModalOpen}
            seriesId={seriesId}
            seasonNumber={seasonNumber}
            onModalClose={handleOrganizeModalClose}
          />

          <InteractiveImportModal
            isOpen={isManageEpisodesOpen}
            seriesId={seriesId}
            seasonNumber={seasonNumber}
            title={title}
            folder={path}
            optionsStore={manageEpisodesOptionsStore}
            showSeries={false}
            allowSeriesChange={false}
            showDelete={true}
            showImportMode={false}
            modalTitle={translate('ManageEpisodes')}
            onModalClose={handleManageEpisodesModalClose}
          />

          <SeriesHistoryModal
            isOpen={isHistoryModalOpen}
            seriesId={seriesId}
            seasonNumber={seasonNumber}
            onModalClose={handleHistoryModalClose}
          />

          <SeasonInteractiveSearchModal
            isOpen={isInteractiveSearchOpen}
            episodeCount={items.length}
            seriesId={seriesId}
            seasonNumber={seasonNumber}
            onModalClose={handleInteractiveSearchClose}
          />
        </>
      ) : null}
    </div>
  );
}

export default SeriesDetailsEpisodeSection;
