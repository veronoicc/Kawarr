import { useQueryClient } from '@tanstack/react-query';
import { useCallback } from 'react';
import useApiMutation from 'Helpers/Hooks/useApiMutation';
import useApiQuery from 'Helpers/Hooks/useApiQuery';
import fetchJson from 'Utilities/Fetch/fetchJson';
import getQueryPath from 'Utilities/Fetch/getQueryPath';
import Franchise from './Franchise';

const headers = () => ({
  'X-Api-Key': window.Sonarr.apiKey,
  'X-Sonarr-Client': 'Sonarr',
});

export const useFranchises = () => {
  return useApiQuery<Franchise[]>({ path: '/franchise' });
};

export const useFranchise = (franchiseId: number | undefined) => {
  return useApiQuery<Franchise>({
    path: `/franchise/${franchiseId}`,
    queryOptions: { enabled: !!franchiseId },
  });
};

export const useUpdateFranchise = (franchiseId: number) => {
  const queryClient = useQueryClient();

  const { mutate, isPending, error } = useApiMutation<Franchise, Franchise>({
    path: `/franchise/${franchiseId}`,
    method: 'PUT',
    mutationOptions: {
      onSuccess: () => {
        queryClient.invalidateQueries({ queryKey: ['/franchise'] });
        queryClient.invalidateQueries({
          queryKey: [`/franchise/${franchiseId}`],
        });
      },
    },
  });

  return { updateFranchise: mutate, isUpdating: isPending, updateError: error };
};

// Used right after an add, before any franchise query exists in the cache.
export const useSetMonitorNewEntries = () => {
  const queryClient = useQueryClient();

  return useCallback(
    async (
      franchiseId: number,
      monitorNewEntries: Franchise['monitorNewEntries']
    ) => {
      const path = getQueryPath(`/franchise/${franchiseId}`);
      const franchise = await fetchJson<Franchise, undefined>({
        path,
        headers: headers(),
      });

      if (franchise.monitorNewEntries !== monitorNewEntries) {
        await fetchJson<Franchise, Franchise>({
          path,
          method: 'PUT',
          headers: headers(),
          body: { ...franchise, monitorNewEntries },
        });
      }

      queryClient.invalidateQueries({ queryKey: ['/franchise'] });
    },
    [queryClient]
  );
};
