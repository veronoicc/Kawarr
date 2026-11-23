import { useQueryClient } from '@tanstack/react-query';
import { useCallback } from 'react';
import useApiMutation from 'Helpers/Hooks/useApiMutation';
import Series from 'Series/Series';
import {
  getImportSeriesItems,
  removeImportSeriesItemByPath,
} from './importSeriesStore';

export const useImportSeries = () => {
  const queryClient = useQueryClient();

  const { isPending, error, mutate } = useApiMutation<Series[], Series[]>({
    path: '/series/import',
    method: 'POST',
    mutationOptions: {
      onSuccess: (data, newSeries) => {
        queryClient.invalidateQueries({ queryKey: ['/rootFolder'] });
        queryClient.setQueryData<Series[]>(['/series'], (oldSeries) => {
          if (!oldSeries) {
            return data;
          }

          return [...oldSeries, ...data];
        });

        newSeries.forEach((series) => {
          removeImportSeriesItemByPath(series.path);
        });
      },
    },
  });

  const importSeries = useCallback(
    (ids: string[]) => {
      const items = getImportSeriesItems(ids);
      const addedIds: string[] = [];

      const allNewSeries = ids.reduce<Series[]>((acc, id) => {
        const item = items.find((i) => i.id === id);
        const selectedSeries = item?.selectedSeries;

        if (!item || !selectedSeries) {
          return acc;
        }

        // The selected entry plus, when requested, the other entries of its franchise the folder's files resolve to.
        const franchiseEntries = (item.folderEntries ?? []).filter(
          (entry) =>
            !selectedSeries.franchiseId ||
            entry.franchiseId === selectedSeries.franchiseId
        );

        const candidates = item.addAllEntries
          ? [selectedSeries, ...franchiseEntries]
          : [selectedSeries];

        candidates.forEach((candidate) => {
          // Make sure the same entry hasn't been added yet.
          if (acc.some((a) => a.aniDbId === candidate.aniDbId)) {
            return;
          }

          acc.push({
            ...candidate,
            monitored: true,
            monitorNewItems: 'all',
            qualityProfileId: item.qualityProfileId,
            path: item.path,
            seasonFolder: true,
            addOptions: {
              monitor: item.monitor,
              searchForMissingEpisodes: false,
              searchForCutoffUnmetEpisodes: false,
            },
            tags: [],
          });
        });

        addedIds.push(id);

        return acc;
      }, []);

      if (allNewSeries.length > 0) {
        mutate(allNewSeries);
      }
    },
    [mutate]
  );

  return {
    isImporting: isPending,
    importError: error,
    importSeries,
  };
};
