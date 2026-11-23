import React, { useCallback, useState } from 'react';
import { useParams } from 'react-router';
import { Tab, TabList, TabPanel, Tabs } from 'react-tabs';
import Alert from 'Components/Alert';
import Label from 'Components/Label';
import Link from 'Components/Link/Link';
import LoadingIndicator from 'Components/Loading/LoadingIndicator';
import NotFound from 'Components/NotFound';
import PageContent from 'Components/Page/PageContent';
import PageContentBody from 'Components/Page/PageContentBody';
import PageToolbar from 'Components/Page/Toolbar/PageToolbar';
import PageToolbarSpacer from 'Components/Page/Toolbar/PageToolbarSpacer';
import ToolbarItem from 'Components/Page/Toolbar/ToolbarItem';
import SectionHeading from 'Components/SectionHeading';
import TableRowCell from 'Components/Table/Cells/TableRowCell';
import Column from 'Components/Table/Column';
import Table from 'Components/Table/Table';
import TableBody from 'Components/Table/TableBody';
import TableRow from 'Components/Table/TableRow';
import { icons, kinds, sizes } from 'Helpers/Props';
import detailsStyles from 'Series/Details/SeriesDetails.module.css';
import SeriesDetailsPath from 'Series/Details/SeriesDetailsPath';
import SeriesPoster from 'Series/SeriesPoster';
import { useSingleSeries } from 'Series/useSeries';
import QualityProfileName from 'Settings/Profiles/Quality/QualityProfileName';
import settingsStyles from 'Settings/Settings.module.css';
import { getFormatLabel } from 'Utilities/Series/animeLabels';
import getSeriesPath from 'Utilities/Series/getSeriesPath';
import monitorNewEntriesOptions from 'Utilities/Series/monitorNewEntriesOptions';
import translate from 'Utilities/String/translate';
import EditFranchiseModal from './EditFranchiseModal';
import Franchise, { FranchiseEntry } from './Franchise';
import FranchiseRelationGraph from './FranchiseRelationGraph';
import { useFranchise } from './useFranchise';
import WatchOrdersTab from './WatchOrdersTab';
import styles from './FranchisePage.module.css';

const columns: Column[] = [
  { name: 'title', label: () => translate('Title'), isVisible: true },
  { name: 'format', label: () => translate('Format'), isVisible: true },
  { name: 'firstAired', label: () => translate('FirstAired'), isVisible: true },
  { name: 'episodes', label: () => translate('Episodes'), isVisible: true },
  { name: 'aniDbId', label: () => translate('AniDbId'), isVisible: true },
];

function FranchiseEntryRow({ entry }: { entry: FranchiseEntry }) {
  const series = useSingleSeries(entry.seriesId);

  return (
    <TableRow>
      <TableRowCell>
        {series ? (
          <Link to={getSeriesPath(series)}>{entry.title}</Link>
        ) : (
          entry.title
        )}
      </TableRowCell>
      <TableRowCell>
        {entry.format === 'unknown' ? '' : getFormatLabel(entry.format)}
      </TableRowCell>
      <TableRowCell>{entry.firstAired?.slice(0, 10)}</TableRowCell>
      <TableRowCell>{entry.episodeCount || ''}</TableRowCell>
      <TableRowCell>{entry.aniDbId}</TableRowCell>
    </TableRow>
  );
}

function FranchiseHeader({ franchise }: { franchise: Franchise }) {
  const { entries = [] } = franchise;
  const rootEntry =
    entries.find((entry) => entry.aniDbId === franchise.rootAniDbId) ??
    entries[0];
  const rootSeries = useSingleSeries(rootEntry?.seriesId);
  const images = rootSeries?.images ?? [];
  const fanartUrl = images.find((image) => image.coverType === 'fanart')?.url;

  return (
    <div className={detailsStyles.header}>
      <div
        className={detailsStyles.backdrop}
        style={fanartUrl ? { backgroundImage: `url(${fanartUrl})` } : undefined}
      >
        <div className={detailsStyles.backdropOverlay} />
      </div>

      <div className={detailsStyles.headerContent}>
        <SeriesPoster
          className={detailsStyles.poster}
          images={images}
          size={500}
          title={franchise.title}
          lazy={false}
        />

        <div className={detailsStyles.info}>
          <div className={detailsStyles.titleRow}>
            <div className={detailsStyles.titleContainer}>
              <div className={detailsStyles.title}>{franchise.title}</div>
            </div>
          </div>

          <div className={detailsStyles.detailsChips}>
            <div className={detailsStyles.chipsRow}>
              <Label
                className={detailsStyles.detailsLabel}
                size={sizes.LARGE}
                icon={icons.SERIES_CONTINUING}
              >
                <span className={detailsStyles.statusName}>
                  {translate('CountEntries', { count: entries.length })}
                </span>
              </Label>

              <Label
                className={detailsStyles.detailsLabel}
                title={translate('MonitorNewEntries')}
                size={sizes.LARGE}
                icon={icons.MONITORED}
              >
                <span className={detailsStyles.monitoredText}>
                  {monitorNewEntriesOptions.find(
                    (option) => option.key === franchise.monitorNewEntries
                  )?.value ?? ''}
                </span>
              </Label>

              <Label
                className={detailsStyles.detailsLabel}
                title={translate('QualityProfile')}
                size={sizes.LARGE}
                icon={icons.PROFILE}
              >
                <span className={detailsStyles.qualityProfileName}>
                  <QualityProfileName
                    qualityProfileId={franchise.qualityProfileId}
                  />
                </span>
              </Label>
            </div>
          </div>

          {franchise.path ? (
            <div className={detailsStyles.heroFooter}>
              <SeriesDetailsPath path={franchise.path} />
            </div>
          ) : null}
        </div>
      </div>
    </div>
  );
}

function FranchisePage() {
  const { franchiseId: franchiseIdParam } = useParams<{
    franchiseId: string;
  }>();
  const franchiseId = Number(franchiseIdParam);

  const isValidId = Number.isInteger(franchiseId) && franchiseId > 0;
  const {
    data: franchise,
    isFetched,
    error,
  } = useFranchise(isValidId ? franchiseId : undefined);
  const [isEditModalOpen, setIsEditModalOpen] = useState(false);

  const handleEditPress = useCallback(() => setIsEditModalOpen(true), []);
  const handleEditModalClose = useCallback(() => setIsEditModalOpen(false), []);

  if (!isValidId) {
    return <NotFound message={translate('FranchiseCannotBeFound')} />;
  }

  if (!isFetched) {
    return (
      <PageContent title={translate('Franchise')}>
        <PageContentBody>
          <LoadingIndicator />
        </PageContentBody>
      </PageContent>
    );
  }

  if (error || !franchise) {
    return <NotFound message={translate('FranchiseCannotBeFound')} />;
  }

  const { entries = [], relations = [] } = franchise;

  return (
    <PageContent title={franchise.title}>
      <PageToolbar>
        <ToolbarItem
          id="edit"
          priority={1}
          groupId="left-a"
          label={translate('Edit')}
          iconName={icons.EDIT}
          onPress={handleEditPress}
        />

        <PageToolbarSpacer />
      </PageToolbar>

      <PageContentBody innerClassName={detailsStyles.innerContentBody}>
        <FranchiseHeader franchise={franchise} />

        <div className={detailsStyles.contentContainer}>
          <Tabs>
            <TabList className={styles.tabList}>
              <Tab
                className={styles.tab}
                selectedClassName={styles.selectedTab}
              >
                {translate('Details')}
              </Tab>

              <Tab
                className={styles.tab}
                selectedClassName={styles.selectedTab}
              >
                {translate('WatchOrders')}
              </Tab>
            </TabList>

            <TabPanel>
              <div className={settingsStyles.pageSection}>
                <SectionHeading title={translate('FranchiseEntries')} />

                {entries.length ? (
                  <Table columns={columns}>
                    <TableBody>
                      {entries.map((entry) => (
                        <FranchiseEntryRow key={entry.aniDbId} entry={entry} />
                      ))}
                    </TableBody>
                  </Table>
                ) : (
                  <Alert kind={kinds.WARNING}>
                    {translate('FranchiseNoEntries')}
                  </Alert>
                )}
              </div>

              <div className={settingsStyles.pageSection}>
                <SectionHeading title={translate('FranchiseRelations')} />

                <FranchiseRelationGraph
                  entries={entries}
                  relations={relations}
                />
              </div>
            </TabPanel>

            <TabPanel>
              <WatchOrdersTab franchise={franchise} />
            </TabPanel>
          </Tabs>
        </div>
      </PageContentBody>

      <EditFranchiseModal
        isOpen={isEditModalOpen}
        franchise={franchise}
        onModalClose={handleEditModalClose}
      />
    </PageContent>
  );
}

export default FranchisePage;
