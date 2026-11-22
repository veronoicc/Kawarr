import React from 'react';
import Alert from 'Components/Alert';
import LoadingIndicator from 'Components/Loading/LoadingIndicator';
import InlineMarkdown from 'Components/Markdown/InlineMarkdown';
import PageContent from 'Components/Page/PageContent';
import PageContentBody from 'Components/Page/PageContentBody';
import PageHeading from 'Components/Page/PageHeading';
import PageToolbar from 'Components/Page/Toolbar/PageToolbar';
import ToolbarItem from 'Components/Page/Toolbar/ToolbarItem';
import Column from 'Components/Table/Column';
import Table from 'Components/Table/Table';
import TableBody from 'Components/Table/TableBody';
import { icons, kinds } from 'Helpers/Props';
import { useSystemStatusData } from 'System/Status/useSystemStatus';
import LogFile from 'typings/LogFile';
import combinePath from 'Utilities/String/combinePath';
import translate from 'Utilities/String/translate';
import LogFilesTableRow from './LogFilesTableRow';
import styles from './LogFiles.module.css';

const columns: Column[] = [
  {
    name: 'filename',
    label: () => translate('Filename'),
    isVisible: true,
  },
  {
    name: 'lastWriteTime',
    label: () => translate('LastWriteTime'),
    isVisible: true,
  },
  {
    name: 'download',
    label: '',
    isVisible: true,
  },
];

interface LogFilesProps {
  isFetching: boolean;
  items: ReadonlyArray<LogFile>;
  isDeleteFilesExecuting: boolean;
  onRefreshPress: () => void;
  onDeleteFilesPress: () => void;
}

function LogFiles({
  isFetching,
  items,
  isDeleteFilesExecuting,
  onRefreshPress,
  onDeleteFilesPress,
  ...otherProps
}: LogFilesProps) {
  const { appData, isWindows } = useSystemStatusData();

  const location = combinePath(isWindows, appData, ['logs']);

  return (
    <PageContent title={translate('LogFiles')}>
      <PageToolbar>
        <ToolbarItem
          id="refresh"
          priority={1}
          groupId="left"
          label={translate('Refresh')}
          iconName={icons.REFRESH}
          spinningName={icons.REFRESH}
          isSpinning={isFetching}
          onPress={onRefreshPress}
        />

        <ToolbarItem
          id="clear"
          priority={1}
          groupId="left"
          label={translate('Clear')}
          iconName={icons.CLEAR}
          isSpinning={isDeleteFilesExecuting}
          onPress={onDeleteFilesPress}
        />
      </PageToolbar>
      <PageContentBody>
        <PageHeading
          scope={translate('System')}
          title={translate('LogFiles')}
        />

        <Alert className={styles.location}>
          <div>
            {translate('LogFilesLocation', {
              location,
            })}
          </div>

          <div>
            <InlineMarkdown data={translate('TheLogLevelDefault')} />
          </div>
        </Alert>

        {isFetching ? <LoadingIndicator /> : null}

        {!isFetching && items.length ? (
          <div>
            <Table columns={columns} {...otherProps}>
              <TableBody>
                {items.map((item) => {
                  return <LogFilesTableRow key={item.id} {...item} />;
                })}
              </TableBody>
            </Table>
          </div>
        ) : null}

        {!isFetching && !items.length ? (
          <Alert kind={kinds.INFO}>{translate('NoLogFiles')}</Alert>
        ) : null}
      </PageContentBody>
    </PageContent>
  );
}

export default LogFiles;
