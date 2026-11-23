import React, { useCallback, useState } from 'react';
import Alert from 'Components/Alert';
import FormInput from 'Components/Form/FormInput';
import FormLabel from 'Components/Form/FormLabel';
import FormRow from 'Components/Form/FormRow';
import Label from 'Components/Label';
import Button from 'Components/Link/Button';
import IconButton from 'Components/Link/IconButton';
import Link from 'Components/Link/Link';
import LoadingIndicator from 'Components/Loading/LoadingIndicator';
import ConfirmModal from 'Components/Modal/ConfirmModal';
import TableRowCell from 'Components/Table/Cells/TableRowCell';
import Column from 'Components/Table/Column';
import Table from 'Components/Table/Table';
import TableBody from 'Components/Table/TableBody';
import TableRow from 'Components/Table/TableRow';
import { icons, inputTypes, kinds, sizes } from 'Helpers/Props';
import { Kind } from 'Helpers/Props/kinds';
import { InputChanged } from 'typings/inputs';
import translate from 'Utilities/String/translate';
import Franchise from './Franchise';
import TmdbImportModal from './TmdbImportModal';
import { useUpdateFranchise } from './useFranchise';
import {
  useCopyWatchOrder,
  useDeleteWatchOrder,
  useInvalidateWatchOrders,
  useMonitorWatchOrder,
  useWatchOrders,
} from './useWatchOrders';
import WatchOrder, { WatchOrderKind } from './WatchOrder';
import WatchOrderEditorModal from './WatchOrderEditorModal';
import styles from './FranchisePage.module.css';

const columns: Column[] = [
  { name: 'name', label: () => translate('Name'), isVisible: true },
  { name: 'kind', label: () => translate('Type'), isVisible: true },
  { name: 'episodes', label: () => translate('Episodes'), isVisible: true },
  { name: 'flags', label: '', isVisible: true },
  { name: 'actions', label: '', isVisible: true },
];

const kindLabels: Record<
  WatchOrderKind,
  { label: string; kind: Exclude<Kind, 'pink'> }
> = {
  release: { label: 'WatchOrderKindRelease', kind: kinds.DEFAULT },
  tmdb: { label: 'WatchOrderKindTmdb', kind: kinds.PRIMARY },
  community: { label: 'WatchOrderKindCommunity', kind: kinds.INFO },
  custom: { label: 'WatchOrderKindCustom', kind: kinds.PURPLE },
};

interface WatchOrderRowProps {
  order: WatchOrder;
  onEditPress: (id: number) => void;
}

function WatchOrderRow({ order, onEditPress }: WatchOrderRowProps) {
  const { copyWatchOrder } = useCopyWatchOrder(order.id);
  const { deleteWatchOrder } = useDeleteWatchOrder(order.id);
  const { monitorWatchOrder, isMonitoring } = useMonitorWatchOrder(order.id);
  const [isMonitorOpen, setIsMonitorOpen] = useState(false);
  const [isDeleteOpen, setIsDeleteOpen] = useState(false);
  const { label, kind } = kindLabels[order.kind];

  const handleEditPress = useCallback(
    () => onEditPress(order.id),
    [order.id, onEditPress]
  );

  const handleCopyPress = useCallback(() => {
    copyWatchOrder(
      translate('DefaultNameCopiedProfile', { name: order.name }),
      {
        onSuccess: (copy) => onEditPress(copy.id),
      }
    );
  }, [copyWatchOrder, onEditPress, order.name]);

  const handleMonitorConfirm = useCallback(() => {
    monitorWatchOrder(undefined, { onSuccess: () => setIsMonitorOpen(false) });
  }, [monitorWatchOrder]);

  const handleDeleteConfirm = useCallback(() => {
    deleteWatchOrder(undefined, { onSuccess: () => setIsDeleteOpen(false) });
  }, [deleteWatchOrder]);

  const handleMonitorOpen = useCallback(() => setIsMonitorOpen(true), []);
  const handleMonitorClose = useCallback(() => setIsMonitorOpen(false), []);
  const handleDeleteOpen = useCallback(() => setIsDeleteOpen(true), []);
  const handleDeleteClose = useCallback(() => setIsDeleteOpen(false), []);

  return (
    <TableRow>
      <TableRowCell>
        <Link onPress={handleEditPress}>{order.name}</Link>
      </TableRowCell>

      <TableRowCell>
        <Label kind={kind}>{translate(label)}</Label>
      </TableRowCell>

      <TableRowCell>{order.itemCount}</TableRowCell>

      <TableRowCell>
        {order.isDefault ? (
          <Label kind={kinds.SUCCESS}>{translate('Default')}</Label>
        ) : null}{' '}
        {order.isRoute ? (
          <Label kind={kinds.WARNING}>{translate('WatchOrderRoute')}</Label>
        ) : null}
      </TableRowCell>

      <TableRowCell>
        <IconButton
          name={icons.CLONE}
          title={translate('CopyAsCustomOrder')}
          onPress={handleCopyPress}
        />

        <IconButton
          name={icons.MONITORED}
          title={translate('MonitorThisOrder')}
          onPress={handleMonitorOpen}
        />

        {order.kind === 'release' ? null : (
          <IconButton
            name={icons.DELETE}
            title={translate('DeleteWatchOrder')}
            onPress={handleDeleteOpen}
          />
        )}

        <ConfirmModal
          isOpen={isMonitorOpen}
          title={translate('MonitorThisOrder')}
          message={translate('MonitorThisOrderMessageText', {
            name: order.name,
          })}
          confirmLabel={translate('Monitor')}
          isSpinning={isMonitoring}
          onConfirm={handleMonitorConfirm}
          onCancel={handleMonitorClose}
        />

        <ConfirmModal
          isOpen={isDeleteOpen}
          kind={kinds.DANGER}
          title={translate('DeleteWatchOrder')}
          message={translate('DeleteWatchOrderMessageText', {
            name: order.name,
          })}
          confirmLabel={translate('Delete')}
          onConfirm={handleDeleteConfirm}
          onCancel={handleDeleteClose}
        />
      </TableRowCell>
    </TableRow>
  );
}

interface WatchOrdersTabProps {
  franchise: Franchise;
}

function WatchOrdersTab({ franchise }: WatchOrdersTabProps) {
  const { data: orders, isFetched, error } = useWatchOrders(franchise.id);
  const { updateFranchise } = useUpdateFranchise(franchise.id);
  const invalidate = useInvalidateWatchOrders();
  const [editor, setEditor] = useState<{ orderId?: number } | null>(null);
  const [isTmdbOpen, setIsTmdbOpen] = useState(false);

  const handleDefaultChange = useCallback(
    ({ value }: InputChanged<number>) => {
      updateFranchise(
        { ...franchise, defaultWatchOrderId: Number(value) || null },
        { onSuccess: invalidate }
      );
    },
    [franchise, updateFranchise, invalidate]
  );

  const handleEditPress = useCallback(
    (orderId: number) => setEditor({ orderId }),
    []
  );

  const handleNewPress = useCallback(() => setEditor({}), []);
  const handleEditorClose = useCallback(() => setEditor(null), []);
  const handleTmdbPress = useCallback(() => setIsTmdbOpen(true), []);
  const handleTmdbClose = useCallback(() => setIsTmdbOpen(false), []);

  if (error) {
    return (
      <Alert kind={kinds.DANGER}>{translate('WatchOrdersLoadError')}</Alert>
    );
  }

  if (!isFetched || !orders) {
    return <LoadingIndicator />;
  }

  return (
    <>
      <div className={styles.watchOrderToolbar}>
        <Button onPress={handleNewPress}>{translate('NewCustomOrder')}</Button>

        <Button onPress={handleTmdbPress}>{translate('ImportFromTmdb')}</Button>
      </div>

      {orders.length ? (
        <>
          <FormRow size={sizes.MEDIUM}>
            <FormLabel>{translate('DefaultWatchOrder')}</FormLabel>

            <FormInput
              type={inputTypes.SELECT}
              name="defaultWatchOrderId"
              value={franchise.defaultWatchOrderId ?? 0}
              values={[
                { key: 0, value: translate('Automatic') },
                ...orders.map((order) => ({
                  key: order.id,
                  value: order.name,
                })),
              ]}
              onChange={handleDefaultChange}
            />
          </FormRow>

          <Table columns={columns}>
            <TableBody>
              {orders.map((order) => (
                <WatchOrderRow
                  key={order.id}
                  order={order}
                  onEditPress={handleEditPress}
                />
              ))}
            </TableBody>
          </Table>
        </>
      ) : (
        <Alert kind={kinds.INFO}>{translate('NoWatchOrders')}</Alert>
      )}

      <WatchOrderEditorModal
        isOpen={!!editor}
        franchise={franchise}
        orderId={editor?.orderId}
        onOpenOrder={handleEditPress}
        onModalClose={handleEditorClose}
      />

      <TmdbImportModal
        isOpen={isTmdbOpen}
        franchiseId={franchise.id}
        onModalClose={handleTmdbClose}
      />
    </>
  );
}

export default WatchOrdersTab;
