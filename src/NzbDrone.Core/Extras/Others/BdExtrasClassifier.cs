using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NzbDrone.Core.Parser.Model;

namespace NzbDrone.Core.Extras.Others
{
    public enum BdExtraKind
    {
        None,
        Extras,
        Trailers
    }

    // BD extras (creditless OP/ED, menus, commercials, previews, PVs): a name token, optionally numbered (NCOP1, NCED 02, PV02, Menu_01, NCOP 01v2).
    // The file is an episode, not an extra, when the name without the token and its number still carries episode numbers and they are the
    // numbers of the whole name: "Title - 05 - Menu 2" is episode 5, "Title S2 - NCOP 01" has nothing left but a season.
    public static class BdExtrasClassifier
    {
        private const string Tokens = @"NCOP|NCED|Creditless[ _.-]?(?:OP|ED)|Menu|CM|Commercial|Preview|Yokoku|PV|Trailer|Teaser|Bonus";

        private static readonly Regex NumberedRegex = new Regex($@"(?<![A-Za-z0-9])(?<token>{Tokens})[ _.-]?\d{{1,3}}(?:v\d)?(?![A-Za-z0-9])", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex BareRegex = new Regex($@"(?<![A-Za-z0-9])(?<token>Creditless|{Tokens})(?![A-Za-z])", RegexOptions.Compiled | RegexOptions.IgnoreCase);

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

            if (!match.Success || IsEpisode(name + extension, remainder + extension))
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

        private static bool IsEpisode(string fullName, string remainder)
        {
            var rest = Parser.Parser.ParsePath(remainder);

            if (rest == null || !(rest.EpisodeNumbers.Any() || rest.AbsoluteEpisodeNumbers.Any()))
            {
                return false;
            }

            var full = Parser.Parser.ParsePath(fullName);

            return full != null && SameNumbers(rest, full);
        }

        private static bool SameNumbers(ParsedEpisodeInfo a, ParsedEpisodeInfo b)
        {
            return a.SeasonNumbers.SequenceEqual(b.SeasonNumbers) &&
                   a.EpisodeNumbers.SequenceEqual(b.EpisodeNumbers) &&
                   a.AbsoluteEpisodeNumbers.SequenceEqual(b.AbsoluteEpisodeNumbers);
        }
    }
}
