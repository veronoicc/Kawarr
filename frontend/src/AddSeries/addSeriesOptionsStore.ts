import { createOptionsStore } from 'Helpers/Hooks/useOptionsStore';
import { MonitorNewEntries, SeriesMonitor } from 'Series/Series';

export interface AddSeriesOptions {
  rootFolderPath: string;
  monitor: SeriesMonitor;
  qualityProfileId: number;
  addFranchise: boolean;
  monitorNewEntries: MonitorNewEntries;
  searchForMissingEpisodes: boolean;
  searchForCutoffUnmetEpisodes: boolean;
  tags: number[];
}

const { useOptions, useOption, setOption } =
  createOptionsStore<AddSeriesOptions>('add_series_options', () => {
    return {
      rootFolderPath: '',
      monitor: 'all',
      qualityProfileId: 0,
      addFranchise: false,
      monitorNewEntries: 'newCoursOnly',
      searchForMissingEpisodes: false,
      searchForCutoffUnmetEpisodes: false,
      tags: [],
    };
  });

export const useAddSeriesOptions = useOptions;
export const useAddSeriesOption = useOption;
export const setAddSeriesOption = setOption;
