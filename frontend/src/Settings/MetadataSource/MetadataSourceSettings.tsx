import React, { useCallback } from 'react';
import Alert from 'Components/Alert';
import FieldSet from 'Components/FieldSet';
import Form from 'Components/Form/Form';
import FormInput from 'Components/Form/FormInput';
import FormInputHelpText from 'Components/Form/FormInputHelpText';
import FormLabel from 'Components/Form/FormLabel';
import FormRow from 'Components/Form/FormRow';
import LoadingIndicator from 'Components/Loading/LoadingIndicator';
import PageContentBody from 'Components/Page/PageContentBody';
import PageHeading from 'Components/Page/PageHeading';
import { inputTypes, kinds } from 'Helpers/Props';
import settingsStyles from 'Settings/Settings.module.css';
import SettingsPage from 'Settings/SettingsPage';
import { InputChanged } from 'typings/inputs';
import titleLanguageOptions from 'Utilities/Series/titleLanguageOptions';
import translate from 'Utilities/String/translate';
import {
  MetadataSourceSettingsModel,
  useManageMetadataSourceSettings,
} from './useMetadataSourceSettings';

function MetadataSourceSettings() {
  const {
    isFetching,
    isFetched,
    error,
    hasPendingChanges,
    hasSettings,
    settings,
    isSaving,
    validationErrors,
    validationWarnings,
    saveSettings,
    updateSetting,
  } = useManageMetadataSourceSettings();

  const handleInputChange = useCallback(
    ({ name, value }: InputChanged<string | number | null>) => {
      updateSetting(name as keyof MetadataSourceSettingsModel, value as never);
    },
    [updateSetting]
  );

  const handleSavePress = useCallback(() => {
    saveSettings();
  }, [saveSettings]);

  return (
    <SettingsPage
      title={translate('MetadataSourceSettings')}
      hasPendingChanges={hasPendingChanges}
      isSaving={isSaving}
      onSavePress={handleSavePress}
    >
      <PageContentBody>
        <div className={settingsStyles.section}>
          <PageHeading
            scope={translate('Settings')}
            title={translate('MetadataSources')}
          />

          {isFetching && !isFetched ? <LoadingIndicator /> : null}

          {!isFetching && error ? (
            <Alert kind={kinds.DANGER}>
              {translate('MetadataSourceSettingsLoadError')}
            </Alert>
          ) : null}

          {hasSettings && isFetched && !error ? (
            <Form
              id="metadataSourceSettings"
              validationErrors={validationErrors}
              validationWarnings={validationWarnings}
            >
              <FieldSet legend={translate('Titles')}>
                <FormRow>
                  <FormLabel>{translate('TitleLanguage')}</FormLabel>

                  <FormInputHelpText
                    text={translate('TitleLanguageHelpText')}
                  />
                  <FormInput
                    type={inputTypes.SELECT}
                    name="titleLanguage"
                    values={titleLanguageOptions}
                    onChange={handleInputChange}
                    {...settings.titleLanguage}
                  />
                </FormRow>
              </FieldSet>

              <FieldSet legend={translate('AniDb')}>
                <FormRow>
                  <FormLabel>{translate('AniDbUsername')}</FormLabel>

                  <FormInputHelpText
                    text={translate('AniDbUsernameHelpText')}
                  />
                  <FormInput
                    type={inputTypes.TEXT}
                    name="aniDbUsername"
                    onChange={handleInputChange}
                    {...settings.aniDbUsername}
                  />
                </FormRow>

                <FormRow>
                  <FormLabel>{translate('AniDbPassword')}</FormLabel>

                  <FormInput
                    type={inputTypes.PASSWORD}
                    name="aniDbPassword"
                    onChange={handleInputChange}
                    {...settings.aniDbPassword}
                  />
                </FormRow>

                <FormRow>
                  <FormLabel>{translate('AniDbUdpPort')}</FormLabel>

                  <FormInputHelpText text={translate('AniDbUdpPortHelpText')} />
                  <FormInput
                    type={inputTypes.NUMBER}
                    name="aniDbUdpPort"
                    min={1}
                    max={65535}
                    onChange={handleInputChange}
                    {...settings.aniDbUdpPort}
                  />
                </FormRow>
              </FieldSet>

              <FieldSet legend={translate('ListProviders')}>
                <FormRow>
                  <FormLabel>{translate('AniListClientId')}</FormLabel>

                  <FormInputHelpText
                    text={translate('AniListClientIdHelpText')}
                  />
                  <FormInput
                    type={inputTypes.TEXT}
                    name="aniListClientId"
                    onChange={handleInputChange}
                    {...settings.aniListClientId}
                  />
                </FormRow>

                <FormRow>
                  <FormLabel>{translate('MalClientId')}</FormLabel>

                  <FormInputHelpText text={translate('MalClientIdHelpText')} />
                  <FormInput
                    type={inputTypes.TEXT}
                    name="malClientId"
                    onChange={handleInputChange}
                    {...settings.malClientId}
                  />
                </FormRow>
              </FieldSet>

              <FieldSet legend={translate('OptionalSources')}>
                <FormRow>
                  <FormLabel>{translate('TmdbApiKey')}</FormLabel>

                  <FormInputHelpText text={translate('TmdbApiKeyHelpText')} />
                  <FormInput
                    type={inputTypes.PASSWORD}
                    name="tmdbApiKey"
                    onChange={handleInputChange}
                    {...settings.tmdbApiKey}
                  />
                </FormRow>

                <FormRow>
                  <FormLabel>{translate('AnimeScheduleToken')}</FormLabel>

                  <FormInputHelpText
                    text={translate('AnimeScheduleTokenHelpText')}
                  />
                  <FormInput
                    type={inputTypes.PASSWORD}
                    name="animeScheduleToken"
                    onChange={handleInputChange}
                    {...settings.animeScheduleToken}
                  />
                </FormRow>

                <FormRow>
                  <FormLabel>{translate('CommunityDataUrl')}</FormLabel>

                  <FormInputHelpText
                    text={translate('CommunityDataUrlHelpText')}
                  />
                  <FormInput
                    type={inputTypes.TEXT}
                    name="communityDataUrl"
                    onChange={handleInputChange}
                    {...settings.communityDataUrl}
                  />
                </FormRow>
              </FieldSet>

              <FieldSet legend={translate('Releases')}>
                <FormRow>
                  <FormLabel>{translate('StreamingDelayMinutes')}</FormLabel>

                  <FormInputHelpText
                    text={translate('StreamingDelayMinutesHelpText')}
                  />
                  <FormInput
                    type={inputTypes.NUMBER}
                    name="streamingDelayMinutes"
                    min={0}
                    unit="minutes"
                    onChange={handleInputChange}
                    {...settings.streamingDelayMinutes}
                  />
                </FormRow>

                <FormRow>
                  <FormLabel>{translate('GroupFallbackHours')}</FormLabel>

                  <FormInputHelpText
                    text={translate('GroupFallbackHoursHelpText')}
                  />
                  <FormInput
                    type={inputTypes.NUMBER}
                    name="groupFallbackHours"
                    min={0}
                    unit="hours"
                    onChange={handleInputChange}
                    {...settings.groupFallbackHours}
                  />
                </FormRow>
              </FieldSet>
            </Form>
          ) : null}

          <FieldSet legend={translate('Sources')}>
            <p>{translate('MetadataSourcesAttribution')}</p>
          </FieldSet>
        </div>
      </PageContentBody>
    </SettingsPage>
  );
}

export default MetadataSourceSettings;
