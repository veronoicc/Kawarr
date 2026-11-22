import React from 'react';
import EpisodeNumber, { EpisodeNumberProps } from './EpisodeNumber';

function SeasonEpisodeNumber(props: EpisodeNumberProps) {
  return <EpisodeNumber showSeasonNumber={true} {...props} />;
}

export default SeasonEpisodeNumber;
