import { useMemo } from 'react';
import useSeries from 'Series/useSeries';

function useExistingSeries(aniDbId: number | undefined) {
  const { data: series = [] } = useSeries();

  return useMemo(() => {
    if (aniDbId == null) {
      return undefined;
    }

    return series.find((s) => s.aniDbId === aniDbId);
  }, [aniDbId, series]);
}

export default useExistingSeries;
