import React from 'react';
import Episode from 'Episode/Episode';
import SeasonEpisodeNumber from 'Episode/SeasonEpisodeNumber';
import formatSeasonNumbers from 'Season/formatSeasonNumbers';

interface EpisodeCellContentProps {
  episodes: Episode[];
  isFullSeason: boolean;
  seasonNumbers: number[];
}

export default function EpisodeCellContent({
  episodes,
  isFullSeason,
  seasonNumbers,
}: EpisodeCellContentProps) {
  if (episodes.length === 0) {
    return '-';
  }

  if (isFullSeason && seasonNumbers.length) {
    return formatSeasonNumbers(seasonNumbers);
  }

  if (episodes.length === 1) {
    const episode = episodes[0];

    return (
      <SeasonEpisodeNumber
        seasonNumber={episode.seasonNumber}
        episodeNumber={episode.episodeNumber}
        absoluteEpisodeNumber={episode.absoluteEpisodeNumber}
      />
    );
  }

  const firstEpisode = episodes[0];
  const lastEpisode = episodes[episodes.length - 1];

  return (
    <>
      <SeasonEpisodeNumber
        seasonNumber={firstEpisode.seasonNumber}
        episodeNumber={firstEpisode.episodeNumber}
        absoluteEpisodeNumber={firstEpisode.absoluteEpisodeNumber}
      />
      {' - '}
      <SeasonEpisodeNumber
        seasonNumber={lastEpisode.seasonNumber}
        episodeNumber={lastEpisode.episodeNumber}
        absoluteEpisodeNumber={lastEpisode.absoluteEpisodeNumber}
      />
    </>
  );
}
