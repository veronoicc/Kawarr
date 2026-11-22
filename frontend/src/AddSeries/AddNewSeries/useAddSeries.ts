import { useQueryClient } from '@tanstack/react-query';
import AddSeries from 'AddSeries/AddSeries';
import { AddSeriesOptions } from 'AddSeries/addSeriesOptionsStore';
import { useSetMonitorNewEntries } from 'Franchise/useFranchise';
import useApiMutation, {
  addOrUpdateQueryClientItem,
} from 'Helpers/Hooks/useApiMutation';
import useApiQuery from 'Helpers/Hooks/useApiQuery';
import Series, { MonitorNewEntries } from 'Series/Series';

type AddSeriesPayload = AddSeries &
  Omit<
    AddSeriesOptions,
    | 'monitor'
    | 'searchForMissingEpisodes'
    | 'searchForCutoffUnmetEpisodes'
    | 'addFranchise'
    | 'monitorNewEntries'
  >;
interface AddSeriesVariables {
  series: AddSeriesPayload;
  monitorNewEntries?: MonitorNewEntries;
}

const DEFAULT_SERIES: AddSeries[] = [];

export const useLookupSeries = (query: string, isEnabled = true) => {
  const result = useApiQuery<AddSeries[]>({
    path: '/series/lookup',
    queryParams: {
      term: query,
    },
    queryOptions: {
      enabled: isEnabled && !!query,
      // Disable refetch on window focus to prevent refetching when the user switch tabs
      refetchOnWindowFocus: false,
    },
  });

  return {
    ...result,
    data: result.data ?? DEFAULT_SERIES,
  };
};

export const useAddSeries = () => {
  const queryClient = useQueryClient();
  const setMonitorNewEntries = useSetMonitorNewEntries();

  const { isPending, error, mutate } = useApiMutation<
    Series,
    AddSeriesPayload,
    AddSeriesVariables
  >({
    path: '/series',
    method: 'POST',
    getRequest: ({ series }) => ({ body: series }),
    mutationOptions: {
      onSuccess: (newSeries, { monitorNewEntries }) => {
        queryClient.setQueryData<Series[]>(['/series'], (oldSeries = []) =>
          addOrUpdateQueryClientItem(oldSeries, newSeries, 'id')
        );

        if (monitorNewEntries && newSeries.franchiseId) {
          setMonitorNewEntries(newSeries.franchiseId, monitorNewEntries);
        }
      },
    },
  });

  return {
    isAdding: isPending,
    addError: error,
    addSeries: mutate,
  };
};
