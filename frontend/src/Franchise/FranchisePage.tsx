import React, { useCallback, useEffect, useState } from 'react';
import { useParams } from 'react-router';
import Alert from 'Components/Alert';
import FormInput from 'Components/Form/FormInput';
import FormInputHelpText from 'Components/Form/FormInputHelpText';
import FormLabel from 'Components/Form/FormLabel';
import FormRow from 'Components/Form/FormRow';
import SpinnerButton from 'Components/Link/SpinnerButton';
import LoadingIndicator from 'Components/Loading/LoadingIndicator';
import NotFound from 'Components/NotFound';
import PageContent from 'Components/Page/PageContent';
import PageContentBody from 'Components/Page/PageContentBody';
import { inputTypes, kinds } from 'Helpers/Props';
import { MonitorNewEntries } from 'Series/Series';
import { InputChanged } from 'typings/inputs';
import { getFormatLabel } from 'Utilities/Series/animeLabels';
import monitorNewEntriesOptions from 'Utilities/Series/monitorNewEntriesOptions';
import translate from 'Utilities/String/translate';
import FranchiseRelationGraph from './FranchiseRelationGraph';
import { useFranchise, useUpdateFranchise } from './useFranchise';
import styles from './FranchisePage.module.css';

function FranchisePage() {
  const { franchiseId: franchiseIdParam } = useParams<{
    franchiseId: string;
  }>();
  const franchiseId = Number(franchiseIdParam);

  const { data: franchise, isFetched, error } = useFranchise(franchiseId);
  const { updateFranchise, isUpdating } = useUpdateFranchise(franchiseId);
  const [monitorNewEntries, setMonitorNewEntries] =
    useState<MonitorNewEntries>('none');

  useEffect(() => {
    if (franchise) {
      setMonitorNewEntries(franchise.monitorNewEntries);
    }
  }, [franchise]);

  const handleMonitorNewEntriesChange = useCallback(
    ({ value }: InputChanged<string>) => {
      setMonitorNewEntries(value as MonitorNewEntries);
    },
    []
  );

  const handleSavePress = useCallback(() => {
    if (franchise) {
      updateFranchise({ ...franchise, monitorNewEntries });
    }
  }, [franchise, monitorNewEntries, updateFranchise]);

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
      <PageContentBody>
        <div className={styles.page}>
          <h2 className={styles.heading}>{franchise.title}</h2>

          <section className={styles.section}>
            <h3 className={styles.sectionTitle}>
              {translate('FranchiseEntries')}
            </h3>

            {entries.length ? (
              <table className={styles.entries}>
                <thead>
                  <tr>
                    <th>{translate('Title')}</th>
                    <th>{translate('Format')}</th>
                    <th>{translate('FirstAired')}</th>
                    <th>{translate('Episodes')}</th>
                    <th>{translate('AniDbId')}</th>
                  </tr>
                </thead>
                <tbody>
                  {entries.map((entry) => (
                    <tr key={entry.aniDbId}>
                      <td>{entry.title}</td>
                      <td>
                        {entry.format === 'unknown'
                          ? ''
                          : getFormatLabel(entry.format)}
                      </td>
                      <td>{entry.firstAired?.slice(0, 10)}</td>
                      <td>{entry.episodeCount || ''}</td>
                      <td>{entry.aniDbId}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            ) : (
              <Alert kind={kinds.WARNING}>
                {translate('FranchiseNoEntries')}
              </Alert>
            )}
          </section>

          <section className={styles.section}>
            <h3 className={styles.sectionTitle}>
              {translate('FranchiseRelations')}
            </h3>

            <FranchiseRelationGraph entries={entries} relations={relations} />
          </section>

          <section className={styles.section}>
            <h3 className={styles.sectionTitle}>
              {translate('FranchiseSettings')}
            </h3>

            <FormRow>
              <FormLabel>{translate('MonitorNewEntries')}</FormLabel>

              <FormInputHelpText
                text={translate('MonitorNewEntriesHelpText')}
              />
              <FormInput
                type={inputTypes.SELECT}
                name="monitorNewEntries"
                value={monitorNewEntries}
                values={monitorNewEntriesOptions}
                onChange={handleMonitorNewEntriesChange}
              />
            </FormRow>

            <SpinnerButton
              kind={kinds.PRIMARY}
              isSpinning={isUpdating}
              isDisabled={monitorNewEntries === franchise.monitorNewEntries}
              onPress={handleSavePress}
            >
              {translate('Save')}
            </SpinnerButton>
          </section>
        </div>
      </PageContentBody>
    </PageContent>
  );
}

export default FranchisePage;
