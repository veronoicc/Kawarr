using System.IO;
using System.Text.RegularExpressions;

namespace NzbDrone.Core.Extras.Others
{
    public enum BdExtraKind
    {
        None,
        Extras,
        Trailers
    }

    // BD extras (creditless OP/ED, menus, commercials, previews, PVs) by file name; tokens are word-bounded, case-insensitive, optionally numbered (NCOP1, PV02).
    public static class BdExtrasClassifier
    {
        private static readonly Regex TokenRegex = new Regex(@"(?<![A-Za-z0-9])(?<token>NCOP|NCED|Creditless|Menu|CM|Commercial|Preview|Yokoku|PV|Trailer|Teaser|Bonus)\d*(?![A-Za-z])",
                                                             RegexOptions.Compiled | RegexOptions.IgnoreCase);

        public static BdExtraKind Classify(string path)
        {
            var match = TokenRegex.Match(Path.GetFileNameWithoutExtension(path));

            if (!match.Success)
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
    }
}
