import React, { useCallback, useState } from 'react';
import Alert from 'Components/Alert';
import Button from 'Components/Link/Button';
import SpinnerButton from 'Components/Link/SpinnerButton';
import LoadingIndicator from 'Components/Loading/LoadingIndicator';
import Modal from 'Components/Modal/Modal';
import ModalBody from 'Components/Modal/ModalBody';
import ModalContent from 'Components/Modal/ModalContent';
import ModalFooter from 'Components/Modal/ModalFooter';
import ModalHeader from 'Components/Modal/ModalHeader';
import TableRowCell from 'Components/Table/Cells/TableRowCell';
import Column from 'Components/Table/Column';
import Table from 'Components/Table/Table';
import TableBody from 'Components/Table/TableBody';
import TableRow from 'Components/Table/TableRow';
import { kinds } from 'Helpers/Props';
import translate from 'Utilities/String/translate';
import { useImportTmdbGroup, useTmdbGroups } from './useWatchOrders';
import { TmdbEpisodeGroup } from './WatchOrder';

const columns: Column[] = [
  { name: 'name', label: () => translate('Name'), isVisible: true },
  { name: 'episodeCount', label: () => translate('Episodes'), isVisible: true },
  { name: 'actions', label: '', isVisible: true },
];

interface TmdbImportModalProps {
  isOpen: boolean;
  franchiseId: number;
  onModalClose: () => void;
}

interface TmdbGroupRowProps {
  group: TmdbEpisodeGroup;
  isImporting: boolean;
  isSpinning: boolean;
  onImportPress: (groupId: string) => void;
}

function TmdbGroupRow({
  group,
  isImporting,
  isSpinning,
  onImportPress,
}: TmdbGroupRowProps) {
  const handlePress = useCallback(
    () => onImportPress(group.id),
    [group.id, onImportPress]
  );

  return (
    <TableRow>
      <TableRowCell>{group.name}</TableRowCell>
      <TableRowCell>{group.episodeCount}</TableRowCell>
      <TableRowCell>
        <SpinnerButton
          isSpinning={isSpinning}
          isDisabled={isImporting}
          onPress={handlePress}
        >
          {translate('Import')}
        </SpinnerButton>
      </TableRowCell>
    </TableRow>
  );
}

function TmdbImportModalContent({
  franchiseId,
  onModalClose,
}: Omit<TmdbImportModalProps, 'isOpen'>) {
  const { data: groups, isFetched, error } = useTmdbGroups(franchiseId, true);
  const { importTmdbGroup, isImporting, importError } = useImportTmdbGroup();
  const [importingId, setImportingId] = useState<string>();
  const [unmappedCount, setUnmappedCount] = useState<number>();

  const handleImportPress = useCallback(
    (groupId: string) => {
      setImportingId(groupId);
      importTmdbGroup(
        { franchiseId, groupId },
        {
          onSuccess: (result) => {
            if (result.unmappedCount) {
              setUnmappedCount(result.unmappedCount);
            } else {
              onModalClose();
            }
          },
        }
      );
    },
    [franchiseId, importTmdbGroup, onModalClose]
  );

  const failure = error ?? importError;

  return (
    <ModalContent onModalClose={onModalClose}>
      <ModalHeader>{translate('ImportFromTmdb')}</ModalHeader>

      <ModalBody>
        {failure ? (
          <Alert kind={kinds.DANGER}>
            {failure.statusBody?.message ?? failure.message}
          </Alert>
        ) : null}

        {unmappedCount ? (
          <Alert kind={kinds.INFO}>
            {translate('TmdbImportUnmapped', { count: unmappedCount })}
          </Alert>
        ) : null}

        {!isFetched && !error ? <LoadingIndicator /> : null}

        {groups?.length ? (
          <Table columns={columns}>
            <TableBody>
              {groups.map((group) => (
                <TmdbGroupRow
                  key={group.id}
                  group={group}
                  isImporting={isImporting}
                  isSpinning={isImporting && importingId === group.id}
                  onImportPress={handleImportPress}
                />
              ))}
            </TableBody>
          </Table>
        ) : null}

        {isFetched && !groups?.length && !error ? (
          <Alert kind={kinds.INFO}>{translate('NoResultsFound')}</Alert>
        ) : null}
      </ModalBody>

      <ModalFooter>
        <Button onPress={onModalClose}>{translate('Close')}</Button>
      </ModalFooter>
    </ModalContent>
  );
}

function TmdbImportModal({ isOpen, ...props }: TmdbImportModalProps) {
  return (
    <Modal isOpen={isOpen} onModalClose={props.onModalClose}>
      <TmdbImportModalContent {...props} />
    </Modal>
  );
}

export default TmdbImportModal;
