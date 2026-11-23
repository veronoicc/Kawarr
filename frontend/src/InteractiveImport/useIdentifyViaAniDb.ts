import useApiMutation from 'Helpers/Hooks/useApiMutation';

export interface AniDbIdentifyResult {
  aniDbId: number;
  aniDbEpisodeId: number;
  seriesId?: number;
  episodeId?: number;
}

const useIdentifyViaAniDb = () => {
  return useApiMutation<AniDbIdentifyResult, { path: string }>({
    path: '/anidb/identify',
    method: 'POST',
  });
};

export default useIdentifyViaAniDb;
