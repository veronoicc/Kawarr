import AddSeries from 'AddSeries/AddSeries';
import useApiQuery from 'Helpers/Hooks/useApiQuery';

const DEFAULT_ENTRIES: AddSeries[] = [];

// Entries the video files in a library folder resolve to (several for franchise folders).
const useFolderEntries = (path: string, isEnabled: boolean) => {
  const { data } = useApiQuery<AddSeries[]>({
    path: '/series/lookup/folder',
    queryParams: { path },
    queryOptions: {
      enabled: isEnabled,
      refetchOnWindowFocus: false,
    },
  });

  return data ?? DEFAULT_ENTRIES;
};

export default useFolderEntries;
