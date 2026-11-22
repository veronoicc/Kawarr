import React, { useCallback } from 'react';
import { useSelect } from 'App/Select/SelectContext';
import TableRowCell from 'Components/Table/Cells/TableRowCell';
import TableSelectCell from 'Components/Table/Cells/TableSelectCell';
import TableRowButton from 'Components/Table/TableRowButton';
import Episode from 'Episode/Episode';
import { icons, kinds } from 'Helpers/Props';
import { SelectStateInputProps } from 'typings/props';
import padNumber from 'Utilities/Number/padNumber';
import translate from 'Utilities/String/translate';
import Icon from '../../Components/Icon';
import styles from './SelectEpisodeRow.module.css';

function getWarningMessage(
  seasonNumber: number | undefined,
  absoluteEpisodeNumber: number | undefined
) {
  return absoluteEpisodeNumber || seasonNumber === 0
    ? ''
    : translate('EpisodeMissingAbsoluteNumber');
}

interface SelectEpisodeRowProps {
  id: number;
  seasonNumber?: number;
  episodeNumber: number;
  absoluteEpisodeNumber: number | undefined;
  title: string;
  airDate: string;
  isSelected?: boolean;
}

function SelectEpisodeRow({
  id,
  seasonNumber,
  episodeNumber,
  absoluteEpisodeNumber,
  title,
  airDate,
}: SelectEpisodeRowProps) {
  const { toggleSelected, useIsSelected } = useSelect<Episode>();
  const isSelected = useIsSelected(id);

  const handleSelectedChange = useCallback(
    ({ id, value, shiftKey = false }: SelectStateInputProps) => {
      toggleSelected({
        id,
        isSelected: value,
        shiftKey,
      });
    },
    [toggleSelected]
  );

  const handlePress = useCallback(() => {
    handleSelectedChange({ id, value: !isSelected, shiftKey: false });
  }, [id, isSelected, handleSelectedChange]);

  const warningMessage = getWarningMessage(seasonNumber, absoluteEpisodeNumber);

  return (
    <TableRowButton onPress={handlePress}>
      <TableSelectCell
        id={id}
        isSelected={isSelected}
        onSelectedChange={handleSelectedChange}
      />

      <TableRowCell>
        {seasonNumber === undefined
          ? episodeNumber
          : `${seasonNumber}x${padNumber(episodeNumber, 2)}`}
        {absoluteEpisodeNumber ? ` (${absoluteEpisodeNumber})` : ''}
        {warningMessage ? (
          <Icon
            className={styles.warning}
            name={icons.WARNING}
            kind={kinds.WARNING}
            title={warningMessage}
          />
        ) : null}
      </TableRowCell>

      <TableRowCell>{title}</TableRowCell>

      <TableRowCell>{airDate}</TableRowCell>
    </TableRowButton>
  );
}

export default SelectEpisodeRow;
