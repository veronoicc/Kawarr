using System.Globalization;
using NLog;
using NzbDrone.Common.Crypto;
using NzbDrone.Common.Disk;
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
        private readonly Logger _logger;

        public Crc32Specification(IConfigService configService, IDiskProvider diskProvider, Logger logger)
        {
            _configService = configService;
            _diskProvider = diskProvider;
            _logger = logger;
        }

        public ImportSpecDecision IsSatisfiedBy(LocalEpisode localEpisode, DownloadClientItem downloadClientItem)
        {
            if (!_configService.VerifyCrc32OnImport || localEpisode.ExistingFile)
            {
                return ImportSpecDecision.Accept();
            }

            // A hash from the folder or download name only describes the file when it is the only one
            var hash = localEpisode.FileEpisodeInfo?.ReleaseHash ?? (localEpisode.OtherVideoFiles ? null : localEpisode.ReleaseHash);

            if (hash is not { Length: 8 } || !uint.TryParse(hash, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var expected))
            {
                return ImportSpecDecision.Accept();
            }

            uint actual;

            using (var stream = _diskProvider.OpenReadStream(localEpisode.Path))
            {
                actual = Crc32.Compute(stream);
            }

            if (actual != expected)
            {
                _logger.Debug("CRC32 of {0} is {1:X8}, release name says {2:X8}", localEpisode.Path, actual, expected);

                return ImportSpecDecision.Reject(ImportRejectionReason.Crc32Mismatch, "CRC32 mismatch (expected {0:X8}, got {1:X8})", expected, actual);
            }

            return ImportSpecDecision.Accept();
        }
    }
}
