using System;
using System.Collections.Generic;
using System.Linq;
using NLog;
using NzbDrone.Common.Disk;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Download;
using NzbDrone.Core.Download.TrackedDownloads;
using NzbDrone.Core.Extras.Others;
using NzbDrone.Core.MediaFiles.EpisodeImport.Aggregation;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.MediaFiles.EpisodeImport
{
    public interface IMakeImportDecision
    {
        List<ImportDecision> GetImportDecisions(List<string> videoFiles, Series series);
        List<ImportDecision> GetImportDecisions(List<string> videoFiles, Series series, bool filterExistingFiles);
        List<ImportDecision> GetImportDecisions(List<string> videoFiles, Series series, DownloadClientItem downloadClientItem, ParsedEpisodeInfo downloadClientItemInfo, ParsedEpisodeInfo folderInfo, bool sceneSource);
        List<ImportDecision> GetImportDecisions(List<string> videoFiles, Series series, DownloadClientItem downloadClientItem, ParsedEpisodeInfo downloadClientItemInfo, ParsedEpisodeInfo folderInfo, bool sceneSource, bool filterExistingFiles);
        ImportDecision GetDecision(LocalEpisode localEpisode, DownloadClientItem downloadClientItem);
    }

    public class ImportDecisionMaker : IMakeImportDecision
    {
        private readonly IEnumerable<IImportDecisionEngineSpecification> _specifications;
        private readonly IMediaFileService _mediaFileService;
        private readonly IAggregationService _aggregationService;
        private readonly IDiskProvider _diskProvider;
        private readonly IDetectSample _detectSample;
        private readonly ITrackedDownloadService _trackedDownloadService;
        private readonly ILocalEpisodeCustomFormatCalculationService _formatCalculator;
        private readonly IParsingService _parsingService;
        private readonly Logger _logger;

        public ImportDecisionMaker(IEnumerable<IImportDecisionEngineSpecification> specifications,
                                   IMediaFileService mediaFileService,
                                   IAggregationService aggregationService,
                                   IDiskProvider diskProvider,
                                   IDetectSample detectSample,
                                   ITrackedDownloadService trackedDownloadService,
                                   ILocalEpisodeCustomFormatCalculationService formatCalculator,
                                   IParsingService parsingService,
                                   Logger logger)
        {
            _specifications = specifications;
            _mediaFileService = mediaFileService;
            _aggregationService = aggregationService;
            _diskProvider = diskProvider;
            _detectSample = detectSample;
            _trackedDownloadService = trackedDownloadService;
            _formatCalculator = formatCalculator;
            _parsingService = parsingService;
            _logger = logger;
        }

        public List<ImportDecision> GetImportDecisions(List<string> videoFiles, Series series)
        {
            return GetImportDecisions(videoFiles, series, false);
        }

        public List<ImportDecision> GetImportDecisions(List<string> videoFiles, Series series, bool filterExistingFiles)
        {
            return GetImportDecisions(videoFiles, series, null, null, null, false, filterExistingFiles);
        }

        public List<ImportDecision> GetImportDecisions(List<string> videoFiles, Series series, DownloadClientItem downloadClientItem, ParsedEpisodeInfo downloadClientItemInfo, ParsedEpisodeInfo folderInfo, bool sceneSource)
        {
            return GetImportDecisions(videoFiles, series, downloadClientItem, downloadClientItemInfo, folderInfo, sceneSource, true, true);
        }

        public List<ImportDecision> GetImportDecisions(List<string> videoFiles, Series series, DownloadClientItem downloadClientItem, ParsedEpisodeInfo downloadClientItemInfo, ParsedEpisodeInfo folderInfo, bool sceneSource, bool filterExistingFiles)
        {
            return GetImportDecisions(videoFiles, series, downloadClientItem, downloadClientItemInfo, folderInfo, sceneSource, filterExistingFiles, false);
        }

        private List<ImportDecision> GetImportDecisions(List<string> videoFiles, Series series, DownloadClientItem downloadClientItem, ParsedEpisodeInfo downloadClientItemInfo, ParsedEpisodeInfo folderInfo, bool sceneSource, bool filterExistingFiles, bool downloadFolder)
        {
            // BD extras (NCOP1, PV02, ...) are not episodes: skipped here, the extras importer places them
            var newFiles = (filterExistingFiles ? _mediaFileService.FilterExistingFiles(videoFiles.ToList(), series) : videoFiles.ToList())
                           .Where(file => BdExtrasClassifier.Classify(file) == BdExtraKind.None)
                           .ToList();

            _logger.Debug("Analyzing {0}/{1} files.", newFiles.Count, videoFiles.Count);

            // If not importing from a scene source (series folder for example), then assume all files are not samples
            // to avoid using media info on every file needlessly (especially if Analyse Media Files is disabled).
            var nonSampleVideoFileCount = sceneSource ? GetNonSampleVideoFileCount(newFiles, series, downloadClientItemInfo, folderInfo) : videoFiles.Count;

            // Files of a tracked download into the entry that was grabbed resolve the way the grab decided
            var trackedRemote = downloadClientItem?.DownloadId.IsNotNullOrWhiteSpace() == true
                ? _trackedDownloadService.Find(downloadClientItem.DownloadId)?.RemoteEpisode
                : null;
            GrabResolutionMode? grabbed = trackedRemote?.Series?.Id == series.Id ? trackedRemote.ResolutionMode : null;

            // A grabbed entry (Title/Explicit) or an untracked download folder may hold a franchise batch; disk scans, manual and existing files never leave their entry
            var mayHoldBatch = grabbed is GrabResolutionMode.Title or GrabResolutionMode.Explicit || (grabbed == null && trackedRemote == null && downloadFolder);

            Func<bool, List<PendingDecision>> aggregate = acrossFranchise => newFiles.Select(file => Aggregate(
                new LocalEpisode
                {
                    Series = series,
                    DownloadClientEpisodeInfo = downloadClientItemInfo,
                    DownloadItem = downloadClientItem,
                    FolderEpisodeInfo = folderInfo,
                    Path = file,
                    SceneSource = sceneSource,
                    ExistingFile = series.Path.IsParentPath(file),
                    OtherVideoFiles = nonSampleVideoFileCount > 1,
                    GrabResolution = grabbed,
                    ResolveAcrossFranchise = acrossFranchise && !series.Path.IsParentPath(file)
                },
                downloadClientItem)).ToList();

            var pending = aggregate(false);

            // The download spans several entries when some files resolve inside this one and others collide with them or resolve to nothing
            if (mayHoldBatch && SpansEntries(pending))
            {
                var second = aggregate(true);

                if (SecondPassIsBetter(pending, second, series))
                {
                    _logger.Debug("Download spans several entries, files resolved across the franchise");

                    pending = second;
                }
            }

            return pending.Select(p => Complete(p, downloadClientItem)).ToList();
        }

        private static bool SpansEntries(List<PendingDecision> pending)
        {
            var resolved = pending.Any(p => p.LocalEpisode.Episodes.Any());
            var unresolved = pending.Any(p => p.LocalEpisode.Episodes.Empty() && !p.LocalEpisode.ExistingFile);

            return resolved && (unresolved || HasCollidingEpisodes(pending));
        }

        // Adopted only when every file keeps a unique episode, no file that resolved before is lost, and files stay in the grabbed entry
        private static bool SecondPassIsBetter(List<PendingDecision> first, List<PendingDecision> second, Series series)
        {
            return !HasCollidingEpisodes(second) &&
                   second.Any(p => p.LocalEpisode.Episodes.Any() && p.LocalEpisode.Series.Id == series.Id) &&
                   second.Count(p => p.LocalEpisode.Episodes.Any()) >= first.Count(p => p.LocalEpisode.Episodes.Any());
        }

        // Two files claiming the same episode with different numbers (05 and 17 both landing on S2e5); 05 + 05v2 or 720p + 1080p are plain duplicates
        private static bool HasCollidingEpisodes(List<PendingDecision> pending)
        {
            var claims = new Dictionary<int, string>();

            foreach (var local in pending.Select(p => p.LocalEpisode).Where(l => l.Episodes.Any()))
            {
                var signature = NumberSignature(local);

                foreach (var id in local.Episodes.Select(e => e.Id).Distinct())
                {
                    if (claims.TryGetValue(id, out var other))
                    {
                        if (other != signature)
                        {
                            return true;
                        }
                    }
                    else
                    {
                        claims[id] = signature;
                    }
                }
            }

            return false;
        }

        private static string NumberSignature(LocalEpisode local)
        {
            var info = local.FileEpisodeInfo;

            return info == null
                ? local.Path
                : $"{info.FullSeason}|{string.Join(",", info.SeasonNumbers)}|{string.Join(",", info.EpisodeNumbers ?? Array.Empty<int>())}|{string.Join(",", info.AbsoluteEpisodeNumbers ?? Array.Empty<int>())}|{string.Join(",", info.SpecialAbsoluteEpisodeNumbers ?? Array.Empty<decimal>())}";
        }

        public ImportDecision GetDecision(LocalEpisode localEpisode, DownloadClientItem downloadClientItem)
        {
            var reasons = _specifications.Select(c => EvaluateSpec(c, localEpisode, downloadClientItem))
                                         .Where(c => c != null);

            return new ImportDecision(localEpisode, reasons.ToArray());
        }

        // Everything up to and including the episode lookup; the specifications run later, once per file, after the entry decision is final
        private PendingDecision Aggregate(LocalEpisode localEpisode, DownloadClientItem downloadClientItem)
        {
            ImportDecision early = null;

            try
            {
                var fileEpisodeInfo = _parsingService.ParsePath(localEpisode.Path);

                localEpisode.FileEpisodeInfo = fileEpisodeInfo;
                localEpisode.Size = _diskProvider.GetFileSize(localEpisode.Path);
                localEpisode.ReleaseType = localEpisode.DownloadClientEpisodeInfo?.ReleaseType ??
                                           localEpisode.FolderEpisodeInfo?.ReleaseType ??
                                           localEpisode.FileEpisodeInfo?.ReleaseType ??
                                           ReleaseType.Unknown;

                _aggregationService.Augment(localEpisode, downloadClientItem);

                if (localEpisode.Episodes.Empty())
                {
                    if (localEpisode.MissingSiblingAniDbId.HasValue)
                    {
                        var title = localEpisode.MissingSiblingTitle.IsNullOrWhiteSpace() ? $"AniDB {localEpisode.MissingSiblingAniDbId}" : localEpisode.MissingSiblingTitle;

                        early = new ImportDecision(localEpisode, new ImportRejection(ImportRejectionReason.EntryNotInLibrary, $"Entry not in library: {title} (add it?)"));
                    }
                    else if (IsPartialSeason(localEpisode))
                    {
                        early = new ImportDecision(localEpisode, new ImportRejection(ImportRejectionReason.PartialSeason, "Partial season packs are not supported"));
                    }
                    else if (IsSeasonExtra(localEpisode))
                    {
                        early = new ImportDecision(localEpisode, new ImportRejection(ImportRejectionReason.SeasonExtra, "Extras are not supported"));
                    }
                    else
                    {
                        early = new ImportDecision(localEpisode, new ImportRejection(ImportRejectionReason.InvalidSeasonOrEpisode, "Invalid season or episode"));
                    }
                }
            }
            catch (AugmentingFailedException)
            {
                early = new ImportDecision(localEpisode, new ImportRejection(ImportRejectionReason.UnableToParse, "Unable to parse file"));
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "Couldn't import file. {0}", localEpisode.Path);

                early = new ImportDecision(localEpisode, new ImportRejection(ImportRejectionReason.Error, "Unexpected error processing file"));
            }

            return new PendingDecision(localEpisode, early);
        }

        private ImportDecision Complete(PendingDecision pending, DownloadClientItem downloadClientItem)
        {
            var localEpisode = pending.LocalEpisode;
            var decision = pending.Early;

            if (decision == null)
            {
                try
                {
                    if (downloadClientItem?.DownloadId.IsNotNullOrWhiteSpace() == true)
                    {
                        var trackedDownload = _trackedDownloadService.Find(downloadClientItem.DownloadId);

                        if (trackedDownload?.RemoteEpisode?.Release?.IndexerFlags != null)
                        {
                            localEpisode.IndexerFlags = trackedDownload.RemoteEpisode.Release.IndexerFlags;
                        }
                    }

                    _formatCalculator.UpdateEpisodeCustomFormats(localEpisode);

                    decision = GetDecision(localEpisode, downloadClientItem);
                }
                catch (Exception ex)
                {
                    _logger.Error(ex, "Couldn't import file. {0}", localEpisode.Path);

                    decision = new ImportDecision(localEpisode, new ImportRejection(ImportRejectionReason.Error, "Unexpected error processing file"));
                }
            }

            if (decision.Rejections.Any())
            {
                _logger.Debug("File rejected for the following reasons: {0}", string.Join(", ", decision.Rejections));
            }
            else
            {
                _logger.Debug("File accepted");
            }

            return decision;
        }

        private sealed record PendingDecision(LocalEpisode LocalEpisode, ImportDecision Early);

        private ImportRejection EvaluateSpec(IImportDecisionEngineSpecification spec, LocalEpisode localEpisode, DownloadClientItem downloadClientItem)
        {
            try
            {
                var result = spec.IsSatisfiedBy(localEpisode, downloadClientItem);

                if (!result.Accepted)
                {
                    return new ImportRejection(result.Reason, result.Message);
                }
            }
            catch (Exception e)
            {
                // e.Data.Add("report", remoteEpisode.Report.ToJson());
                // e.Data.Add("parsed", remoteEpisode.ParsedEpisodeInfo.ToJson());
                _logger.Error(e, "Couldn't evaluate decision on {0}", localEpisode.Path);
                return new ImportRejection(ImportRejectionReason.DecisionError, $"{spec.GetType().Name}: {e.Message}");
            }

            return null;
        }

        private int GetNonSampleVideoFileCount(List<string> videoFiles, Series series, ParsedEpisodeInfo downloadClientItemInfo, ParsedEpisodeInfo folderInfo)
        {
            var isPossibleSpecialEpisode = downloadClientItemInfo?.IsPossibleSpecialEpisode ?? false;

            // If we might already have a special, don't try to get it from the folder info.
            isPossibleSpecialEpisode = isPossibleSpecialEpisode || (folderInfo?.IsPossibleSpecialEpisode ?? false);

            return videoFiles.Count(file =>
            {
                var sample = _detectSample.IsSample(series, file, isPossibleSpecialEpisode);

                if (sample == DetectSampleResult.Sample)
                {
                    return false;
                }

                return true;
            });
        }

        private bool IsPartialSeason(LocalEpisode localEpisode)
        {
            var downloadClientEpisodeInfo = localEpisode.DownloadClientEpisodeInfo;
            var folderEpisodeInfo = localEpisode.FolderEpisodeInfo;
            var fileEpisodeInfo = localEpisode.FileEpisodeInfo;

            if (downloadClientEpisodeInfo != null && downloadClientEpisodeInfo.IsPartialSeason)
            {
                return true;
            }

            if (folderEpisodeInfo != null && folderEpisodeInfo.IsPartialSeason)
            {
                return true;
            }

            if (fileEpisodeInfo != null && fileEpisodeInfo.IsPartialSeason)
            {
                return true;
            }

            return false;
        }

        private bool IsSeasonExtra(LocalEpisode localEpisode)
        {
            var downloadClientEpisodeInfo = localEpisode.DownloadClientEpisodeInfo;
            var folderEpisodeInfo = localEpisode.FolderEpisodeInfo;
            var fileEpisodeInfo = localEpisode.FileEpisodeInfo;

            if (downloadClientEpisodeInfo != null && downloadClientEpisodeInfo.IsSeasonExtra)
            {
                return true;
            }

            if (folderEpisodeInfo != null && folderEpisodeInfo.IsSeasonExtra)
            {
                return true;
            }

            if (fileEpisodeInfo != null && fileEpisodeInfo.IsSeasonExtra)
            {
                return true;
            }

            return false;
        }
    }
}
