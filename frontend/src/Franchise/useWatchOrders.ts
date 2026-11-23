import { useQueryClient } from '@tanstack/react-query';
import useApiMutation from 'Helpers/Hooks/useApiMutation';
import useApiQuery from 'Helpers/Hooks/useApiQuery';
import WatchOrder, {
  TmdbEpisodeGroup,
  TmdbImportResult,
  WatchOrderItem,
} from './WatchOrder';

export const useWatchOrders = (franchiseId: number) => {
  return useApiQuery<WatchOrder[]>({
    path: '/watchorder',
    queryParams: { franchiseId },
  });
};

export const useWatchOrder = (id: number | undefined) => {
  return useApiQuery<WatchOrder>({
    path: `/watchorder/${id}`,
    queryOptions: { enabled: !!id },
  });
};

export const useTmdbGroups = (franchiseId: number, enabled: boolean) => {
  return useApiQuery<TmdbEpisodeGroup[]>({
    path: '/watchorder/tmdbgroups',
    queryParams: { franchiseId },
    queryOptions: { enabled, retry: false },
  });
};

export interface WatchOrderBody {
  franchiseId?: number;
  name: string;
  isRoute: boolean;
  items: Pick<WatchOrderItem, 'aniDbId' | 'aniDbEpisodeNumber' | 'note'>[];
}

// Alternate-route badges on episodes depend on the orders, so any change refreshes both.
export function useInvalidateWatchOrders() {
  const queryClient = useQueryClient();

  return () =>
    queryClient.invalidateQueries({
      predicate: ({ queryKey }) =>
        ['/watchorder', '/episode'].some((path) =>
          String(queryKey[0]).startsWith(path)
        ),
    });
}

export const useCreateWatchOrder = () => {
  const invalidate = useInvalidateWatchOrders();

  const { mutate, isPending, error } = useApiMutation<
    WatchOrder,
    WatchOrderBody
  >({
    path: '/watchorder',
    method: 'POST',
    mutationOptions: { onSuccess: invalidate },
  });

  return {
    createWatchOrder: mutate,
    isCreating: isPending,
    createError: error,
  };
};

export const useUpdateWatchOrder = (id: number) => {
  const invalidate = useInvalidateWatchOrders();

  const { mutate, isPending, error } = useApiMutation<
    WatchOrder,
    WatchOrderBody
  >({
    path: `/watchorder/${id}`,
    method: 'PUT',
    mutationOptions: { onSuccess: invalidate },
  });

  return {
    updateWatchOrder: mutate,
    isUpdating: isPending,
    updateError: error,
  };
};

export const useDeleteWatchOrder = (id: number) => {
  const invalidate = useInvalidateWatchOrders();

  const { mutate } = useApiMutation<unknown, undefined, void>({
    path: `/watchorder/${id}`,
    method: 'DELETE',
    getRequest: () => ({}),
    mutationOptions: { onSuccess: invalidate },
  });

  return { deleteWatchOrder: mutate };
};

export const useCopyWatchOrder = (id: number) => {
  const invalidate = useInvalidateWatchOrders();

  const { mutate, isPending } = useApiMutation<
    WatchOrder,
    { name: string },
    string
  >({
    path: `/watchorder/${id}/copy`,
    method: 'POST',
    getRequest: (name) => ({ body: { name } }),
    mutationOptions: { onSuccess: invalidate },
  });

  return { copyWatchOrder: mutate, isCopying: isPending };
};

export const useMonitorWatchOrder = (id: number) => {
  const queryClient = useQueryClient();
  const invalidate = useInvalidateWatchOrders();

  const { mutate, isPending } = useApiMutation<unknown, undefined, void>({
    path: `/watchorder/${id}/monitor`,
    method: 'POST',
    getRequest: () => ({}),
    mutationOptions: {
      onSuccess: () => {
        invalidate();
        queryClient.invalidateQueries({ queryKey: ['/series'] });
        queryClient.invalidateQueries({ queryKey: ['/franchise'] });
      },
    },
  });

  return { monitorWatchOrder: mutate, isMonitoring: isPending };
};

export const useImportTmdbGroup = () => {
  const invalidate = useInvalidateWatchOrders();

  const { mutate, isPending, error } = useApiMutation<
    TmdbImportResult,
    { franchiseId: number; groupId: string }
  >({
    path: '/watchorder/tmdbimport',
    method: 'POST',
    mutationOptions: { onSuccess: invalidate },
  });

  return {
    importTmdbGroup: mutate,
    isImporting: isPending,
    importError: error,
  };
};
