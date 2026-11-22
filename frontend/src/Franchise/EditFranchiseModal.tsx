import React, { useCallback, useState } from 'react';
import Form from 'Components/Form/Form';
import FormInput from 'Components/Form/FormInput';
import FormInputHelpText from 'Components/Form/FormInputHelpText';
import FormLabel from 'Components/Form/FormLabel';
import FormRow from 'Components/Form/FormRow';
import Button from 'Components/Link/Button';
import SpinnerErrorButton from 'Components/Link/SpinnerErrorButton';
import Modal from 'Components/Modal/Modal';
import ModalBody from 'Components/Modal/ModalBody';
import ModalContent from 'Components/Modal/ModalContent';
import ModalFooter from 'Components/Modal/ModalFooter';
import ModalHeader from 'Components/Modal/ModalHeader';
import { inputTypes, sizes } from 'Helpers/Props';
import { InputChanged } from 'typings/inputs';
import monitorNewEntriesOptions from 'Utilities/Series/monitorNewEntriesOptions';
import translate from 'Utilities/String/translate';
import Franchise from './Franchise';
import { useUpdateFranchise } from './useFranchise';

interface EditFranchiseModalProps {
  isOpen: boolean;
  franchise: Franchise;
  onModalClose: () => void;
}

function EditFranchiseModalContent({
  franchise,
  onModalClose,
}: Omit<EditFranchiseModalProps, 'isOpen'>) {
  const { updateFranchise, isUpdating, updateError } = useUpdateFranchise(
    franchise.id
  );
  const [changes, setChanges] = useState<Partial<Franchise>>({});
  const settings = { ...franchise, ...changes };

  const handleInputChange = useCallback(
    ({ name, value }: InputChanged<string | number | number[]>) => {
      setChanges((current) => ({ ...current, [name]: value }));
    },
    []
  );

  const handleSavePress = useCallback(() => {
    updateFranchise({ ...franchise, ...changes }, { onSuccess: onModalClose });
  }, [franchise, changes, updateFranchise, onModalClose]);

  return (
    <ModalContent onModalClose={onModalClose}>
      <ModalHeader>
        {translate('EditSeriesModalHeader', { title: franchise.title })}
      </ModalHeader>

      <ModalBody>
        <Form>
          <FormRow size={sizes.MEDIUM}>
            <FormLabel>{translate('MonitorNewEntries')}</FormLabel>

            <FormInputHelpText text={translate('MonitorNewEntriesHelpText')} />
            <FormInput
              type={inputTypes.SELECT}
              name="monitorNewEntries"
              value={settings.monitorNewEntries}
              values={monitorNewEntriesOptions}
              onChange={handleInputChange}
            />
          </FormRow>

          <FormRow size={sizes.MEDIUM}>
            <FormLabel>{translate('QualityProfile')}</FormLabel>

            <FormInput
              type={inputTypes.QUALITY_PROFILE_SELECT}
              name="qualityProfileId"
              value={settings.qualityProfileId}
              onChange={handleInputChange}
            />
          </FormRow>

          <FormRow size={sizes.MEDIUM}>
            <FormLabel>{translate('RootFolder')}</FormLabel>

            <FormInput
              type={inputTypes.ROOT_FOLDER_SELECT}
              name="rootFolderPath"
              value={settings.rootFolderPath}
              onChange={handleInputChange}
            />
          </FormRow>

          <FormRow size={sizes.MEDIUM}>
            <FormLabel>{translate('Tags')}</FormLabel>

            <FormInput
              type={inputTypes.TAG}
              name="tags"
              value={settings.tags ?? []}
              onChange={handleInputChange}
            />
          </FormRow>
        </Form>
      </ModalBody>

      <ModalFooter>
        <Button onPress={onModalClose}>{translate('Cancel')}</Button>

        <SpinnerErrorButton
          error={updateError}
          isSpinning={isUpdating}
          isDisabled={Object.keys(changes).length === 0}
          onPress={handleSavePress}
        >
          {translate('Save')}
        </SpinnerErrorButton>
      </ModalFooter>
    </ModalContent>
  );
}

function EditFranchiseModal({
  isOpen,
  franchise,
  onModalClose,
}: EditFranchiseModalProps) {
  return (
    <Modal isOpen={isOpen} onModalClose={onModalClose}>
      <EditFranchiseModalContent
        franchise={franchise}
        onModalClose={onModalClose}
      />
    </Modal>
  );
}

export default EditFranchiseModal;
