using System;
using System.Globalization;
using System.IO;
using NLog;
using NzbDrone.Common.Cache;
using NzbDrone.Common.Crypto;
using NzbDrone.Common.Disk;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.Download;
using NzbDrone.Core.Parser.Model;

namespace NzbDrone.Core.MediaFiles.EpisodeImport.Specifications
{
    // Fansub release names carry the file's CRC32 ("[ABCD1234]"): a corrupt download must not reach the library.
    public class Crc32Specification : IImportDecisionEngineSpecification
    {
        private readonly IConfigService _configService;
        private readonly IDiskProvider _diskProvider;
        private readonly ICached<uint> _cache;
        private readonly Logger _logger;

        public Crc32Specification(IConfigService configService, IDiskProvider diskProvider, ICacheManager cacheManager, Logger logger)
        {
            _configService = configService;
            _diskProvider = diskProvider;
            _cache = cacheManager.GetCache<uint>(GetType());
            _logger = logger;
        }

        public ImportSpecDecision IsSatisfiedBy(LocalEpisode localEpisode, DownloadClientItem downloadClientItem)
        {
            if (!_configService.VerifyCrc32OnImport || localEpisode.ExistingFile)
            {
                return ImportSpecDecision.Accept();
            }

            var hash = localEpisode.FileEpisodeInfo?.ReleaseHash;

            if (hash.IsNullOrWhiteSpace())
            {
                hash = localEpisode.ReleaseHash;
            }

            // Only a hash that is part of this file's own name describes it (a folder or download hash covers many files)
            if (hash.IsNullOrWhiteSpace() || !Path.GetFileName(localEpisode.Path).Contains(hash, StringComparison.OrdinalIgnoreCase))
            {
                return ImportSpecDecision.Accept();
            }

            if (hash is not { Length: 8 } || !uint.TryParse(hash, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var expected))
            {
                return ImportSpecDecision.Accept();
            }

            // Files are hashed once: the spec chain can run several times per file (re-evaluation, second pass)
            var key = $"{localEpisode.Path}|{_diskProvider.GetFileSize(localEpisode.Path)}|{_diskProvider.FileGetLastWrite(localEpisode.Path).Ticks}";
            var actual = _cache.Get(key, () => ComputeCrc(localEpisode.Path), TimeSpan.FromMinutes(30));

            if (actual != expected)
            {
                _logger.Debug("CRC32 of {0} is {1:X8}, release name says {2:X8}", localEpisode.Path, actual, expected);

                return ImportSpecDecision.Reject(ImportRejectionReason.Crc32Mismatch, "CRC32 mismatch (expected {0:X8}, got {1:X8})", expected, actual);
            }

            return ImportSpecDecision.Accept();
        }

        private uint ComputeCrc(string path)
        {
            using var stream = _diskProvider.OpenReadStream(path);

            return Crc32.Compute(stream);
        }
    }
}
