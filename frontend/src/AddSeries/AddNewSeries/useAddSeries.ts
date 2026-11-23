import { useQueryClient } from '@tanstack/react-query';
import AddSeries from 'AddSeries/AddSeries';
import { AddSeriesOptions } from 'AddSeries/addSeriesOptionsStore';
import useApiMutation, {
  addOrUpdateQueryClientItem,
} from 'Helpers/Hooks/useApiMutation';
import useApiQuery from 'Helpers/Hooks/useApiQuery';
import Series from 'Series/Series';

type AddSeriesPayload = AddSeries &
  Omit<
    AddSeriesOptions,
    | 'monitor'
    | 'searchForMissingEpisodes'
    | 'searchForCutoffUnmetEpisodes'
    | 'addFranchise'
    | 'monitorNewEntries'
  >;

const DEFAULT_SERIES: AddSeries[] = [];

export const useLookupSeries = (
  query: string,
  isEnabled = true,
  isFolderName = false
) => {
  const result = useApiQuery<AddSeries[]>({
    path: '/series/lookup',
    queryParams: {
      term: query,
      isFolderName,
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

  const { isPending, error, mutate } = useApiMutation<Series, AddSeriesPayload>(
    {
      path: '/series',
      method: 'POST',
      mutationOptions: {
        onSuccess: (newSeries) => {
          queryClient.setQueryData<Series[]>(['/series'], (oldSeries = []) =>
            addOrUpdateQueryClientItem(oldSeries, newSeries, 'id')
          );
        },
      },
    }
  );

  return {
    isAdding: isPending,
    addError: error,
    addSeries: mutate,
  };
};
