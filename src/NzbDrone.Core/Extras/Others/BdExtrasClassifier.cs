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

    // BD extras (creditless OP/ED, menus, commercials, previews, PVs): a name token, optionally numbered (NCOP1, NCED 02, PV02, Menu_01),
    // on a file that is not an episode once the token and its number are taken out of the name. So "Title - 05 - Menu 2",
    // "Title - 05 - Preview of the Finale" and "S01E05 - Today's Menu" stay episodes, "Title - NCOP 01" does not.
    public static class BdExtrasClassifier
    {
        private const string Tokens = "NCOP|NCED|Creditless|Menu|CM|Commercial|Preview|Yokoku|PV|Trailer|Teaser|Bonus";

        private static readonly Regex NumberedRegex = new Regex($@"(?<![A-Za-z0-9])(?<token>{Tokens})[ _.-]?\d{{1,3}}(?![A-Za-z0-9])", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex BareRegex = new Regex($@"(?<![A-Za-z0-9])(?<token>{Tokens})(?![A-Za-z])", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        public static BdExtraKind Classify(string path)
        {
            var name = Path.GetFileNameWithoutExtension(path);
            var extension = Path.GetExtension(path);
            var match = NumberedRegex.Match(name);
            var remainder = match.Success ? name.Remove(match.Index, match.Length).Insert(match.Index, " ") : name;

            if (!match.Success)
            {
                match = BareRegex.Match(name);
            }

            if (!match.Success || ParsesAsEpisode(remainder + extension))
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

        private static bool ParsesAsEpisode(string fileName)
        {
            var info = Parser.Parser.ParsePath(fileName);

            return info != null && (info.FullSeason ||
                                    info.EpisodeNumbers.Any() ||
                                    info.AbsoluteEpisodeNumbers.Any() ||
                                    info.SpecialAbsoluteEpisodeNumbers.Any());
        }
    }
}
