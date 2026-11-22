import React, { useMemo } from 'react';
import {
  useQueueDetails,
  useQueueDetailsForSeries,
} from 'Activity/Queue/Details/QueueDetailsProvider';
import Label from 'Components/Label';
import { icons, kinds, sizes } from 'Helpers/Props';
import { Kind } from 'Helpers/Props/kinds';

function getEpisodeCountKind(
  monitored: boolean,
  episodeFileCount: number,
  episodeCount: number,
  isDownloading: boolean
) {
  if (isDownloading) {
    return kinds.PURPLE;
  }

  if (episodeFileCount === episodeCount && episodeCount > 0) {
    return kinds.SUCCESS;
  }

  if (!monitored) {
    return kinds.WARNING;
  }

  if (episodeCount === 0) {
    return kinds.DEFAULT;
  }

  return kinds.DANGER;
}

function getEpisodeCountIcon(kind: Kind) {
  switch (kind) {
    case kinds.PURPLE:
      return icons.DOWNLOADING;
    case kinds.SUCCESS:
      return icons.CHECK;
    case kinds.WARNING:
      return icons.UNMONITORED;
    case kinds.DEFAULT:
      return icons.NOT_AIRED;
    default:
      return icons.MISSING;
  }
}

interface SeasonProgressLabelProps {
  className: string;
  seriesId: number;
  seasonNumber: number;
  monitored: boolean;
  episodeCount: number;
  episodeFileCount: number;
  episodeIds?: number[];
  episodeIdsWithFiles?: number[];
}

function SeasonProgressLabel({
  className,
  seriesId,
  seasonNumber,
  monitored,
  episodeCount,
  episodeFileCount,
  episodeIds,
  episodeIdsWithFiles,
}: SeasonProgressLabelProps) {
  const seasonQueueDetails = useQueueDetailsForSeries(seriesId, seasonNumber);
  const queue = useQueueDetails();

  // Sections are AniDB episode types, so count only queued episodes of this section when given.
  const queueDetails = useMemo(() => {
    if (!episodeIds) {
      return seasonQueueDetails;
    }

    return queue.reduce(
      (acc, item) => {
        if (item.trackedDownloadState === 'imported') {
          return acc;
        }

        item.episodeIds?.forEach((id) => {
          if (episodeIds.includes(id)) {
            acc.count++;

            if (episodeIdsWithFiles?.includes(id)) {
              acc.episodesWithFiles++;
            }
          }
        });

        return acc;
      },
      { count: 0, episodesWithFiles: 0 }
    );
  }, [episodeIds, episodeIdsWithFiles, queue, seasonQueueDetails]);

  const newDownloads = queueDetails.count - queueDetails.episodesWithFiles;
  const text = newDownloads
    ? `${episodeFileCount} + ${newDownloads} / ${episodeCount}`
    : `${episodeFileCount} / ${episodeCount}`;

  const kind = getEpisodeCountKind(
    monitored,
    episodeFileCount,
    episodeCount,
    queueDetails.count > 0
  );

  return (
    <Label
      className={className}
      kind={kind}
      size={sizes.LARGE}
      icon={getEpisodeCountIcon(kind)}
    >
      <span>{text}</span>
    </Label>
  );
}

export default SeasonProgressLabel;
