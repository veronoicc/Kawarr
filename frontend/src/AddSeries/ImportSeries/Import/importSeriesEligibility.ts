import type { ImportSeriesItem } from './importSeriesStore';

type ImportSeriesEligibilityItem = Pick<
  ImportSeriesItem,
  'id' | 'selectedSeries'
>;

export type ImportSeriesEligibility =
  | 'ready'
  | 'unmatched'
  | 'existing'
  | 'duplicate';

export interface ImportSeriesEligibilityResult {
  eligibilityById: Map<string, ImportSeriesEligibility>;
  duplicateIdsByAniDbId: Map<number, string[]>;
}

export interface ImportSeriesSelectionResult {
  importableIds: string[];
  duplicateIdsToDeselect: Set<string>;
}

export function getImportSeriesSelection(
  { eligibilityById, duplicateIdsByAniDbId }: ImportSeriesEligibilityResult,
  selectedIds: string[]
): ImportSeriesSelectionResult {
  const selectedIdSet = new Set(selectedIds);
  const chosenDuplicateIds = new Set<string>();
  const duplicateIdsToDeselect = new Set<string>();

  duplicateIdsByAniDbId.forEach((duplicateIds) => {
    let hasChosenId = false;

    duplicateIds.forEach((duplicateId) => {
      if (!selectedIdSet.has(duplicateId)) {
        return;
      }

      if (hasChosenId) {
        duplicateIdsToDeselect.add(duplicateId);
      } else {
        chosenDuplicateIds.add(duplicateId);
        hasChosenId = true;
      }
    });
  });

  const importableIds = selectedIds.filter((id) => {
    const status = eligibilityById.get(id);

    return status === 'ready' || chosenDuplicateIds.has(id);
  });

  return { importableIds, duplicateIdsToDeselect };
}

export function getImportSeriesEligibility(
  items: ImportSeriesEligibilityItem[],
  existingAniDbIds: Set<number>
): ImportSeriesEligibilityResult {
  const idsByAniDbId = items.reduce<Map<number, string[]>>((ids, item) => {
    const aniDbId = item.selectedSeries?.aniDbId;

    if (aniDbId != null) {
      const existingIds = ids.get(aniDbId);

      if (existingIds) {
        existingIds.push(item.id);
      } else {
        ids.set(aniDbId, [item.id]);
      }
    }

    return ids;
  }, new Map());

  const eligibilityById = items.reduce<Map<string, ImportSeriesEligibility>>(
    (eligibility, item) => {
      const aniDbId = item.selectedSeries?.aniDbId;
      let status: ImportSeriesEligibility = 'unmatched';

      if (aniDbId != null && existingAniDbIds.has(aniDbId)) {
        status = 'existing';
      } else if (
        aniDbId != null &&
        (idsByAniDbId.get(aniDbId)?.length ?? 0) > 1
      ) {
        status = 'duplicate';
      } else if (aniDbId != null) {
        status = 'ready';
      }

      eligibility.set(item.id, status);

      return eligibility;
    },
    new Map()
  );

  const duplicateIdsByAniDbId = new Map<number, string[]>();

  idsByAniDbId.forEach((ids, aniDbId) => {
    if (ids.length > 1 && !existingAniDbIds.has(aniDbId)) {
      duplicateIdsByAniDbId.set(aniDbId, ids);
    }
  });

  return {
    eligibilityById,
    duplicateIdsByAniDbId,
  };
}
