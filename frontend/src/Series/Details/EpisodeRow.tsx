import moment from 'moment-timezone';
import React, { useCallback } from 'react';
import Icon from 'Components/Icon';
import Label from 'Components/Label';
import MonitorToggleButton from 'Components/MonitorToggleButton';
import TableRowCell from 'Components/Table/Cells/TableRowCell';
import Column from 'Components/Table/Column';
import TableRow from 'Components/Table/TableRow';
import Popover from 'Components/Tooltip/Popover';
import Tooltip from 'Components/Tooltip/Tooltip';
import EpisodeFormats from 'Episode/EpisodeFormats';
import EpisodeSearchCell from 'Episode/EpisodeSearchCell';
import EpisodeStatus from 'Episode/EpisodeStatus';
import EpisodeTitleLink from 'Episode/EpisodeTitleLink';
import IndexerFlags from 'Episode/IndexerFlags';
import EpisodeFileLanguages from 'EpisodeFile/EpisodeFileLanguages';
import { useEpisodeFile } from 'EpisodeFile/EpisodeFileProvider';
import MediaInfo from 'EpisodeFile/MediaInfo';
import { icons, kinds } from 'Helpers/Props';
import { useSingleSeries } from 'Series/useSeries';
import { useUiSettingsValues } from 'Settings/UI/useUiSettings';
import MediaInfoModel from 'typings/MediaInfo';
import formatDateTime from 'Utilities/Date/formatDateTime';
import formatBytes from 'Utilities/Number/formatBytes';
import formatCustomFormatScore from 'Utilities/Number/formatCustomFormatScore';
import formatRuntime from 'Utilities/Number/formatRuntime';
import translate from 'Utilities/String/translate';
import styles from './EpisodeRow.module.css';

const formatSeasonEpisode = (season?: number, episode?: number) =>
  season == null || episode == null ? '' : `S${season}E${episode}`;

interface EpisodeRowProps {
  id: number;
  seriesId: number;
  episodeFileId?: number;
  monitored: boolean;
  seasonNumber: number;
  episodeNumber: number;
  absoluteEpisodeNumber?: number;
  airDateUtc?: string;
  runtime?: number;
  finaleType?: string;
  title: string;
  aniDbEpisodeNumber?: string;
  tmdbSeasonNumber?: number;
  tmdbEpisodeNumber?: number;
  tvdbSeasonNumber?: number;
  tvdbEpisodeNumber?: number;
  isFiller?: boolean;
  isRecap?: boolean;
  alternateRoutes?: string[];
  isSaving?: boolean;
  // episodeFilePath?: string;
  // episodeFileRelativePath?: string;
  // episodeFileSize?: number;
  // releaseGroup?: string;
  // customFormats?: CustomFormat[];
  // customFormatScore: number;
  // indexerFlags?: number;
  mediaInfo?: MediaInfoModel;
  columns: Column[];
  onMonitorEpisodePress: (
    episodeId: number,
    value: boolean,
    { shiftKey }: { shiftKey: boolean }
  ) => void;
}

function EpisodeRow({
  id,
  seriesId,
  episodeFileId,
  monitored,
  seasonNumber,
  episodeNumber,
  absoluteEpisodeNumber,
  airDateUtc,
  runtime,
  finaleType,
  title,
  aniDbEpisodeNumber,
  tmdbSeasonNumber,
  tmdbEpisodeNumber,
  tvdbSeasonNumber,
  tvdbEpisodeNumber,
  isFiller,
  isRecap,
  alternateRoutes,
  isSaving,
  // episodeFilePath,
  // episodeFileRelativePath,
  // episodeFileSize,
  // releaseGroup,
  // customFormats = [],
  // customFormatScore,
  // indexerFlags = 0,
  columns,
  onMonitorEpisodePress,
}: EpisodeRowProps) {
  const { title: seriesTitle, monitored: seriesMonitored } =
    useSingleSeries(seriesId)!;
  const { shortDateFormat, timeFormat, showRelativeDates } =
    useUiSettingsValues();
  const episodeFile = useEpisodeFile(episodeFileId);

  const customFormats = episodeFile?.customFormats ?? [];
  const customFormatScore = episodeFile?.customFormatScore ?? 0;

  const handleMonitorEpisodePress = useCallback(
    (monitored: boolean, options: { shiftKey: boolean }) => {
      onMonitorEpisodePress(id, monitored, options);
    },
    [id, onMonitorEpisodePress]
  );

  return (
    <TableRow>
      {columns.map((column) => {
        const { name, isVisible } = column;

        if (!isVisible) {
          return null;
        }

        if (name === 'monitored') {
          return (
            <TableRowCell key={name} className={styles.monitored}>
              <MonitorToggleButton
                monitored={monitored}
                isDisabled={!seriesMonitored && !monitored}
                isSaving={isSaving}
                onPress={handleMonitorEpisodePress}
              />
            </TableRowCell>
          );
        }

        if (name === 'absoluteEpisodeNumber') {
          return (
            <TableRowCell key={name} className={styles.episodeNumberAnime}>
              {absoluteEpisodeNumber ?? ''}
            </TableRowCell>
          );
        }

        if (name === 'episodeNumber') {
          return (
            <TableRowCell key={name} className={styles.episodeNumberAnime}>
              {episodeNumber}
            </TableRowCell>
          );
        }

        if (name === 'aniDbEpisodeNumber') {
          return (
            <TableRowCell key={name} className={styles.episodeNumberAnime}>
              {aniDbEpisodeNumber}
            </TableRowCell>
          );
        }

        if (name === 'tmdbNumber') {
          return (
            <TableRowCell key={name} className={styles.episodeNumberAnime}>
              {formatSeasonEpisode(tmdbSeasonNumber, tmdbEpisodeNumber)}
            </TableRowCell>
          );
        }

        if (name === 'tvdbNumber') {
          return (
            <TableRowCell key={name} className={styles.episodeNumberAnime}>
              {formatSeasonEpisode(tvdbSeasonNumber, tvdbEpisodeNumber)}
            </TableRowCell>
          );
        }

        if (name === 'title') {
          return (
            <TableRowCell key={name} className={styles.title}>
              <EpisodeTitleLink
                episodeId={id}
                seriesId={seriesId}
                episodeTitle={title}
                episodeEntity="episodes"
                finaleType={finaleType}
              />

              {isFiller ? (
                <Label className={styles.badge} kind={kinds.WARNING}>
                  {translate('Filler')}
                </Label>
              ) : null}

              {isRecap ? (
                <Label className={styles.badge} kind={kinds.INFO}>
                  {translate('Recap')}
                </Label>
              ) : null}

              {alternateRoutes?.length ? (
                <Label className={styles.badge} kind={kinds.PURPLE}>
                  {translate('AlternateRoutes', {
                    routes: alternateRoutes.join(', '),
                  })}
                </Label>
              ) : null}
            </TableRowCell>
          );
        }

        if (name === 'path') {
          return <TableRowCell key={name}>{episodeFile?.path}</TableRowCell>;
        }

        if (name === 'relativePath') {
          return (
            <TableRowCell key={name}>{episodeFile?.relativePath}</TableRowCell>
          );
        }

        if (name === 'airDateUtc') {
          return (
            <TableRowCell key={name} className={styles.airDate}>
              {airDateUtc
                ? formatDateTime(
                    moment.utc(airDateUtc).tz('Asia/Tokyo'),
                    shortDateFormat,
                    timeFormat,
                    { includeRelativeDay: showRelativeDates }
                  )
                : ''}
            </TableRowCell>
          );
        }

        if (name === 'runtime') {
          return (
            <TableRowCell key={name} className={styles.runtime}>
              {formatRuntime(runtime)}
            </TableRowCell>
          );
        }

        if (name === 'customFormats') {
          return (
            <TableRowCell key={name}>
              <EpisodeFormats formats={customFormats} />
            </TableRowCell>
          );
        }

        if (name === 'customFormatScore') {
          return (
            <TableRowCell key={name} className={styles.customFormatScore}>
              <Tooltip
                anchor={formatCustomFormatScore(
                  customFormatScore,
                  customFormats.length
                )}
                tooltip={<EpisodeFormats formats={customFormats} />}
                position="left"
              />
            </TableRowCell>
          );
        }

        if (name === 'languages') {
          return (
            <TableRowCell key={name} className={styles.languages}>
              <EpisodeFileLanguages episodeFileId={episodeFileId} />
            </TableRowCell>
          );
        }

        if (name === 'audioInfo') {
          return (
            <TableRowCell key={name} className={styles.audio}>
              <MediaInfo type="audio" episodeFileId={episodeFileId} />
            </TableRowCell>
          );
        }

        if (name === 'audioLanguages') {
          return (
            <TableRowCell key={name} className={styles.audioLanguages}>
              <MediaInfo type="audioLanguages" episodeFileId={episodeFileId} />
            </TableRowCell>
          );
        }

        if (name === 'subtitleLanguages') {
          return (
            <TableRowCell key={name} className={styles.subtitles}>
              <MediaInfo type="subtitles" episodeFileId={episodeFileId} />
            </TableRowCell>
          );
        }

        if (name === 'videoCodec') {
          return (
            <TableRowCell key={name} className={styles.video}>
              <MediaInfo type="video" episodeFileId={episodeFileId} />
            </TableRowCell>
          );
        }

        if (name === 'videoDynamicRangeType') {
          return (
            <TableRowCell key={name} className={styles.videoDynamicRangeType}>
              <MediaInfo
                type="videoDynamicRangeType"
                episodeFileId={episodeFileId}
              />
            </TableRowCell>
          );
        }

        if (name === 'size') {
          return (
            <TableRowCell key={name} className={styles.size}>
              {!!episodeFile?.size && formatBytes(episodeFile?.size)}
            </TableRowCell>
          );
        }

        if (name === 'releaseGroup') {
          return (
            <TableRowCell key={name} className={styles.releaseGroup}>
              {episodeFile?.releaseGroup}
            </TableRowCell>
          );
        }

        if (name === 'indexerFlags') {
          return (
            <TableRowCell key={name} className={styles.indexerFlags}>
              {episodeFile?.indexerFlags ? (
                <Popover
                  anchor={<Icon name={icons.FLAG} kind="default" />}
                  title={translate('IndexerFlags')}
                  body={
                    <IndexerFlags indexerFlags={episodeFile?.indexerFlags} />
                  }
                  position="left"
                />
              ) : null}
            </TableRowCell>
          );
        }

        if (name === 'status') {
          return (
            <TableRowCell key={name} className={styles.status}>
              <EpisodeStatus episodeId={id} episodeFileId={episodeFileId} />
            </TableRowCell>
          );
        }

        if (name === 'actions') {
          return (
            <EpisodeSearchCell
              key={name}
              episodeId={id}
              episodeEntity="episodes"
              seriesId={seriesId}
              seriesTitle={seriesTitle}
              seasonNumber={seasonNumber}
              episodeNumber={episodeNumber}
              episodeTitle={title}
            />
          );
        }

        return null;
      })}
    </TableRow>
  );
}

export default EpisodeRow;
