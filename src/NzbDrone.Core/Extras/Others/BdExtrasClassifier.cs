using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace NzbDrone.Core.Extras.Others
{
    public enum BdExtraKind
    {
        None,
        Extras,
        Trailers
    }

    // BD extras (creditless OP/ED, menus, commercials, previews, PVs): a name token (word-bounded, case-insensitive, optionally numbered: NCOP1, PV02)
    // on a file that does not parse as an episode. "Title - 05 - Preview of the Finale" and "S01E05 - Today's Menu" are episodes, not extras.
    public static class BdExtrasClassifier
    {
        private static readonly Regex TokenRegex = new Regex(@"(?<![A-Za-z0-9])(?<token>NCOP|NCED|Creditless|Menu|CM|Commercial|Preview|Yokoku|PV|Trailer|Teaser|Bonus)\d*(?![A-Za-z])",
                                                             RegexOptions.Compiled | RegexOptions.IgnoreCase);

        public static BdExtraKind Classify(string path)
        {
            var match = TokenRegex.Match(Path.GetFileNameWithoutExtension(path));

            if (!match.Success || ParsesAsEpisode(path))
            {
                return BdExtraKind.None;
            }

            switch (match.Groups["token"].Value.ToLowerInvariant())
            {
                case "pv":
                case "trailer":
                case "teaser":
                    return BdExtraKind.Trailers;
                default:
                    return BdExtraKind.Extras;
            }
        }

        private static bool ParsesAsEpisode(string path)
        {
            var info = Parser.Parser.ParsePath(path);

            return info != null && (info.FullSeason ||
                                    info.EpisodeNumbers.Any() ||
                                    info.AbsoluteEpisodeNumbers.Any() ||
                                    info.SpecialAbsoluteEpisodeNumbers.Any());
        }
    }
}
