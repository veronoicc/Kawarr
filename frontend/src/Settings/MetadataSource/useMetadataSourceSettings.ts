import { TitleLanguage } from 'Settings/UI/useUiSettings';
import { useManageSettings } from 'Settings/useSettings';

export interface MetadataSourceSettingsModel {
  titleLanguage: TitleLanguage;
  aniDbUsername: string;
  aniDbPassword: string;
  aniDbUdpPort: number;
  aniListClientId: string;
  malClientId: string;
  tmdbApiKey: string;
  animeScheduleToken: string;
  communityDataUrl: string;
  streamingDelayMinutes: number;
  groupFallbackHours: number;
}

export const useManageMetadataSourceSettings = () => {
  return useManageSettings<MetadataSourceSettingsModel>(
    '/config/metadatasource'
  );
};
