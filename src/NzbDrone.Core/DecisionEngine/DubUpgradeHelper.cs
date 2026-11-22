using System.Linq;
using NzbDrone.Core.DecisionEngine.Specifications;
using NzbDrone.Core.Languages;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.DecisionEngine
{
    public static class DubUpgradeHelper
    {
        // A dub release upgrades a file when the entry prefers Dub/DualAudio, the release carries English audio and the
        // existing file is known to lack it: at least one tagged audio language (und/empty ignored), none English,
        // and no English-audio release attributes recorded for the file.
        public static bool IsDubUpgrade(Series series, EpisodeFile file, ReleaseAttribute releaseAttributes)
        {
            if (series?.AudioPreference is not (AudioPreference.Dub or AudioPreference.DualAudio) ||
                (releaseAttributes & AudioPreferenceSpecification.EnglishAudioAttributes) == 0 ||
                file == null ||
                (file.ReleaseAttributes & AudioPreferenceSpecification.EnglishAudioAttributes) != 0)
            {
                return false;
            }

            var languages = (file.MediaInfo?.AudioStreams ?? [])
                .Select(s => s.Language)
                .Where(l => !string.IsNullOrWhiteSpace(l) && !l.Equals("und", System.StringComparison.OrdinalIgnoreCase))
                .Select(l => (IsoLanguages.Find(l) ?? IsoLanguages.FindByName(l))?.Language)
                .ToList();

            return languages.Any(l => l != null) && !languages.Any(l => l == Language.English);
        }
    }
}
