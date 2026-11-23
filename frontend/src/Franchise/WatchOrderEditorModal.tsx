import { arrayMove, move } from '@dnd-kit/helpers';
import { DragDropProvider, DragEndEvent, DragOverEvent } from '@dnd-kit/react';
import { useSortable } from '@dnd-kit/react/sortable';
import classNames from 'classnames';
import React, { useCallback, useRef, useState } from 'react';
import Form from 'Components/Form/Form';
import FormInput from 'Components/Form/FormInput';
import FormLabel from 'Components/Form/FormLabel';
import FormRow from 'Components/Form/FormRow';
import Label from 'Components/Label';
import Button from 'Components/Link/Button';
import IconButton from 'Components/Link/IconButton';
import Link from 'Components/Link/Link';
import SpinnerButton from 'Components/Link/SpinnerButton';
import SpinnerErrorButton from 'Components/Link/SpinnerErrorButton';
import LoadingIndicator from 'Components/Loading/LoadingIndicator';
import Modal from 'Components/Modal/Modal';
import ModalBody from 'Components/Modal/ModalBody';
import ModalContent from 'Components/Modal/ModalContent';
import ModalFooter from 'Components/Modal/ModalFooter';
import ModalHeader from 'Components/Modal/ModalHeader';
import SectionHeading from 'Components/SectionHeading';
import SortableHandle from 'Components/Sortable/SortableHandle';
import Episode from 'Episode/Episode';
import useApiQuery from 'Helpers/Hooks/useApiQuery';
import { icons, inputTypes, kinds, sizes } from 'Helpers/Props';
import { CheckInputChanged, InputChanged } from 'typings/inputs';
import translate from 'Utilities/String/translate';
import Franchise, { FranchiseEntry } from './Franchise';
import {
  useCopyWatchOrder,
  useCreateWatchOrder,
  useUpdateWatchOrder,
  useWatchOrder,
} from './useWatchOrders';
import WatchOrder, { WatchOrderItem } from './WatchOrder';
import styles from './WatchOrderEditorModal.module.css';

type EditorItem = WatchOrderItem & { uid: number };

const itemKey = (aniDbId: number, epno: string) =>
  `${aniDbId}:${epno.toUpperCase()}`;

interface WatchOrderEditorRowProps {
  item: EditorItem;
  index: number;
  isFirst: boolean;
  isLast: boolean;
  isEditable: boolean;
  onMove: (uid: number, offset: number) => void;
  onRemove: (uid: number) => void;
}

function WatchOrderEditorRow({
  item,
  index,
  isFirst,
  isLast,
  isEditable,
  onMove,
  onRemove,
}: WatchOrderEditorRowProps) {
  const { ref, handleRef, isDragging } = useSortable({
    id: item.uid,
    index,
    disabled: !isEditable,
  });

  const itemLabel = `${item.seriesTitle ?? item.aniDbId} ${
    item.aniDbEpisodeNumber
  }`;

  const handleRemovePress = useCallback(
    () => onRemove(item.uid),
    [item.uid, onRemove]
  );

  const moveOptions = [
    {
      isDisabled: isFirst,
      label: translate('MoveItemUp', { item: itemLabel }),
      onPress: () => onMove(item.uid, -1),
    },
    {
      isDisabled: isLast,
      label: translate('MoveItemDown', { item: itemLabel }),
      onPress: () => onMove(item.uid, 1),
    },
  ];

  return (
    <div ref={ref} className={styles.itemContainer}>
      <div className={classNames(styles.item, isDragging && styles.isDragging)}>
        <div className={styles.position}>{index + 1}</div>

        <div
          className={classNames(
            styles.itemTitle,
            !item.inLibrary && styles.notInLibrary
          )}
        >
          <span className={styles.seriesTitle}>
            {item.seriesTitle ?? item.aniDbId}
          </span>{' '}
          {item.aniDbEpisodeNumber}
          {item.episodeTitle ? ` - ${item.episodeTitle}` : null}
        </div>

        {item.inLibrary ? null : (
          <Label kind={kinds.WARNING}>{translate('NotInLibrary')}</Label>
        )}

        {item.seriesId ? null : (
          <Link
            className={styles.addEntry}
            to={`/add/new?term=${encodeURIComponent(`anidb:${item.aniDbId}`)}`}
          >
            {translate('AddEntry')}
          </Link>
        )}

        {isEditable ? (
          <>
            <IconButton
              name={icons.REMOVE}
              title={translate('Remove')}
              onPress={handleRemovePress}
            />

            <SortableHandle
              className={styles.dragHandle}
              handleRef={handleRef}
              label={itemLabel}
              options={moveOptions}
            />
          </>
        ) : null}
      </div>
    </div>
  );
}

interface AddEpisodeRowProps {
  entry: FranchiseEntry;
  episode: Episode;
  present: Set<string>;
  onAdd: (item: Omit<EditorItem, 'uid'>) => void;
}

function AddEpisodeRow({ entry, episode, present, onAdd }: AddEpisodeRowProps) {
  const epno = episode.aniDbEpisodeNumber ?? String(episode.episodeNumber);
  const isPresent = present.has(itemKey(entry.aniDbId, epno));

  const handleAddPress = useCallback(() => {
    onAdd({
      position: 0,
      aniDbId: entry.aniDbId,
      aniDbEpisodeNumber: epno,
      inLibrary: true,
      seriesId: entry.seriesId,
      seriesTitle: entry.title,
      episodeId: episode.id,
      episodeTitle: episode.title,
      seasonNumber: episode.seasonNumber,
      episodeNumber: episode.episodeNumber,
      monitored: episode.monitored,
      hasFile: episode.hasFile,
    });
  }, [entry, episode, epno, onAdd]);

  if (isPresent) {
    return null;
  }

  return (
    <div className={styles.addRow}>
      <div className={styles.itemTitle}>
        {epno} - {episode.title}
      </div>

      <IconButton
        name={icons.ADD}
        title={translate('Add')}
        onPress={handleAddPress}
      />
    </div>
  );
}

interface AddEpisodesProps {
  franchise: Franchise;
  present: Set<string>;
  onAdd: (item: Omit<EditorItem, 'uid'>) => void;
}

function AddEpisodes({ franchise, present, onAdd }: AddEpisodesProps) {
  const entries = franchise.entries ?? [];
  const [seriesId, setSeriesId] = useState(entries[0]?.seriesId);
  const entry = entries.find((e) => e.seriesId === seriesId);

  const { data: episodes = [] } = useApiQuery<Episode[]>({
    path: '/episode',
    queryParams: { seriesId },
    queryOptions: { enabled: !!seriesId },
  });

  const handleEntryChange = useCallback(
    ({ value }: InputChanged<number>) => setSeriesId(Number(value)),
    []
  );

  return (
    <>
      <SectionHeading title={translate('AddEpisodes')} />

      <FormRow size={sizes.MEDIUM}>
        <FormLabel>{translate('Series')}</FormLabel>

        <FormInput
          type={inputTypes.SELECT}
          name="seriesId"
          value={seriesId}
          values={entries.map((e) => ({ key: e.seriesId, value: e.title }))}
          onChange={handleEntryChange}
        />
      </FormRow>

      <div className={styles.addList}>
        {entry
          ? episodes.map((episode) => (
              <AddEpisodeRow
                key={episode.id}
                entry={entry}
                episode={episode}
                present={present}
                onAdd={onAdd}
              />
            ))
          : null}
      </div>
    </>
  );
}

interface WatchOrderEditorContentProps {
  franchise: Franchise;
  order?: WatchOrder;
  onOpenOrder: (id: number) => void;
  onModalClose: () => void;
}

function WatchOrderEditorContent({
  franchise,
  order,
  onOpenOrder,
  onModalClose,
}: WatchOrderEditorContentProps) {
  const isEditable = !order || order.kind === 'custom';
  const nextUid = useRef(0);
  const withUid = useCallback(
    (item: WatchOrderItem): EditorItem => ({ ...item, uid: nextUid.current++ }),
    []
  );

  const [name, setName] = useState(order?.name ?? '');
  const [isRoute, setIsRoute] = useState(order?.isRoute ?? false);
  const [items, setItems] = useState<EditorItem[]>(() =>
    (order?.items ?? []).map(withUid)
  );
  const [dragUids, setDragUids] = useState<number[] | null>(null);
  const displayedItems = dragUids
    ? dragUids.map((uid) => items.find((item) => item.uid === uid)!)
    : items;

  const { createWatchOrder, isCreating, createError } = useCreateWatchOrder();
  const { updateWatchOrder, isUpdating, updateError } = useUpdateWatchOrder(
    order?.id ?? 0
  );
  const { copyWatchOrder, isCopying } = useCopyWatchOrder(order?.id ?? 0);

  const handleNameChange = useCallback(
    ({ value }: InputChanged<string>) => setName(value),
    []
  );

  const handleRouteChange = useCallback(
    ({ value }: CheckInputChanged) => setIsRoute(value),
    []
  );

  const handleDragStart = useCallback(
    () => setDragUids(items.map((item) => item.uid)),
    [items]
  );

  const handleDragOver = useCallback((event: DragOverEvent) => {
    setDragUids((current) => (current ? move(current, event) : current));
  }, []);

  const handleDragEnd = useCallback(
    (event: DragEndEvent) => {
      if (dragUids && !event.canceled) {
        const moved = move(dragUids, event);

        setItems((current) =>
          moved.map((uid) => current.find((item) => item.uid === uid)!)
        );
      }

      setDragUids(null);
    },
    [dragUids]
  );

  const handleMove = useCallback((uid: number, offset: number) => {
    setItems((current) => {
      const index = current.findIndex((item) => item.uid === uid);
      const nextIndex = index + offset;

      return index === -1 || nextIndex < 0 || nextIndex >= current.length
        ? current
        : arrayMove([...current], index, nextIndex);
    });
  }, []);

  const handleRemove = useCallback((uid: number) => {
    setItems((current) => current.filter((item) => item.uid !== uid));
  }, []);

  const handleAdd = useCallback(
    (item: Omit<EditorItem, 'uid'>) => {
      setItems((current) => [...current, withUid(item)]);
    },
    [withUid]
  );

  const handleSavePress = useCallback(() => {
    const body = {
      name,
      isRoute,
      items: items.map(({ aniDbId, aniDbEpisodeNumber, note }) => ({
        aniDbId,
        aniDbEpisodeNumber,
        note,
      })),
    };

    if (order) {
      updateWatchOrder(body, { onSuccess: onModalClose });
    } else {
      createWatchOrder(
        { ...body, franchiseId: franchise.id },
        { onSuccess: onModalClose }
      );
    }
  }, [
    name,
    isRoute,
    items,
    order,
    franchise.id,
    updateWatchOrder,
    createWatchOrder,
    onModalClose,
  ]);

  const handleCopyPress = useCallback(() => {
    copyWatchOrder(
      translate('DefaultNameCopiedProfile', { name: order?.name ?? '' }),
      { onSuccess: (copy) => onOpenOrder(copy.id) }
    );
  }, [copyWatchOrder, onOpenOrder, order?.name]);

  const present = new Set(
    items.map((item) => itemKey(item.aniDbId, item.aniDbEpisodeNumber))
  );

  return (
    <ModalContent onModalClose={onModalClose}>
      <ModalHeader>
        {order
          ? translate('EditWatchOrder', { name: order.name })
          : translate('NewCustomOrder')}
      </ModalHeader>

      <ModalBody>
        <Form>
          <FormRow size={sizes.MEDIUM}>
            <FormLabel>{translate('Name')}</FormLabel>

            <FormInput
              type={inputTypes.TEXT}
              name="name"
              value={name}
              readOnly={!isEditable}
              onChange={handleNameChange}
            />
          </FormRow>

          <FormRow size={sizes.MEDIUM}>
            <FormLabel>{translate('MarkAsRoute')}</FormLabel>

            <FormInput
              type={inputTypes.CHECK}
              name="isRoute"
              value={isRoute}
              isDisabled={!isEditable}
              onChange={handleRouteChange}
            />
          </FormRow>
        </Form>

        <SectionHeading title={translate('Episodes')} />

        <DragDropProvider
          onDragStart={handleDragStart}
          onDragOver={handleDragOver}
          onDragEnd={handleDragEnd}
        >
          <div className={styles.items}>
            {displayedItems.map((item, index) => (
              <WatchOrderEditorRow
                key={item.uid}
                item={item}
                index={index}
                isFirst={index === 0}
                isLast={index === displayedItems.length - 1}
                isEditable={isEditable}
                onMove={handleMove}
                onRemove={handleRemove}
              />
            ))}
          </div>
        </DragDropProvider>

        {isEditable ? (
          <AddEpisodes
            franchise={franchise}
            present={present}
            onAdd={handleAdd}
          />
        ) : null}
      </ModalBody>

      <ModalFooter>
        <Button onPress={onModalClose}>
          {isEditable ? translate('Cancel') : translate('Close')}
        </Button>

        {isEditable ? (
          <SpinnerErrorButton
            error={createError ?? updateError}
            isSpinning={isCreating || isUpdating}
            isDisabled={!name.trim()}
            onPress={handleSavePress}
          >
            {translate('Save')}
          </SpinnerErrorButton>
        ) : (
          <SpinnerButton isSpinning={isCopying} onPress={handleCopyPress}>
            {translate('CopyAsCustomOrder')}
          </SpinnerButton>
        )}
      </ModalFooter>
    </ModalContent>
  );
}

function ExistingOrderContent({
  orderId,
  ...props
}: Omit<WatchOrderEditorContentProps, 'order'> & { orderId: number }) {
  const { data: order } = useWatchOrder(orderId);

  // Mount the editor once the order (with its items) is loaded so the draft starts from it
  return order?.items ? (
    <WatchOrderEditorContent key={order.id} {...props} order={order} />
  ) : (
    <ModalContent onModalClose={props.onModalClose}>
      <ModalBody>
        <LoadingIndicator />
      </ModalBody>
    </ModalContent>
  );
}

interface WatchOrderEditorModalProps {
  isOpen: boolean;
  franchise: Franchise;
  // undefined = new custom order
  orderId?: number;
  onOpenOrder: (id: number) => void;
  onModalClose: () => void;
}

function WatchOrderEditorModal({
  isOpen,
  franchise,
  orderId,
  onOpenOrder,
  onModalClose,
}: WatchOrderEditorModalProps) {
  return (
    <Modal isOpen={isOpen} size={sizes.LARGE} onModalClose={onModalClose}>
      {orderId ? (
        <ExistingOrderContent
          franchise={franchise}
          orderId={orderId}
          onOpenOrder={onOpenOrder}
          onModalClose={onModalClose}
        />
      ) : (
        <WatchOrderEditorContent
          franchise={franchise}
          onOpenOrder={onOpenOrder}
          onModalClose={onModalClose}
        />
      )}
    </Modal>
  );
}

export default WatchOrderEditorModal;
