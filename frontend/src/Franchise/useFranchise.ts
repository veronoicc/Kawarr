import { useQueryClient } from '@tanstack/react-query';
import useApiMutation from 'Helpers/Hooks/useApiMutation';
import useApiQuery from 'Helpers/Hooks/useApiQuery';
import Franchise from './Franchise';

export const useFranchises = (enabled = true) => {
  return useApiQuery<Franchise[]>({
    path: '/franchise',
    queryOptions: { enabled, staleTime: 30 * 1000 },
  });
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
