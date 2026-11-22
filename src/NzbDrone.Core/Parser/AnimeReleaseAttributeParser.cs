using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Annotations;

namespace NzbDrone.Core.Parser
{
    [Flags]
    public enum ReleaseAttribute : long
    {
        None = 0,
        [FieldOption(label: "ReleaseAttributeDualAudio")]
        DualAudio = 1L << 0,
        [FieldOption(label: "ReleaseAttributeMultiAudio")]
        MultiAudio = 1L << 1,
        [FieldOption(label: "ReleaseAttributeDubOnly")]
        DubOnly = 1L << 2,
        [FieldOption(label: "ReleaseAttributeJapaneseAudio")]
        JapaneseAudio = 1L << 3,
        [FieldOption(label: "ReleaseAttributeEnglishAudio")]
        EnglishAudio = 1L << 4,
        [FieldOption(label: "ReleaseAttributeSoftsubs")]
        Softsubs = 1L << 5,
        [FieldOption(label: "ReleaseAttributeHardsubs")]
        Hardsubs = 1L << 6,
        [FieldOption(label: "ReleaseAttributeAssSubs")]
        AssSubs = 1L << 7,
        [FieldOption(label: "ReleaseAttributeSrtSubs")]
        SrtSubs = 1L << 8,
        [FieldOption(label: "ReleaseAttributeMultiSubs")]
        MultiSubs = 1L << 9,
        [FieldOption(label: "ReleaseAttributeOfficialSubs")]
        OfficialSubs = 1L << 10,
        [FieldOption(label: "ReleaseAttributeFansub")]
        Fansub = 1L << 11,
        [FieldOption(label: "ReleaseAttributeTenBit")]
        TenBit = 1L << 12,
        [FieldOption(label: "ReleaseAttributeHevc")]
        Hevc = 1L << 13,
        [FieldOption(label: "ReleaseAttributeAv1")]
        Av1 = 1L << 14,
        [FieldOption(label: "ReleaseAttributeMiniEncode")]
        MiniEncode = 1L << 15,
        [FieldOption(label: "ReleaseAttributeUncensored")]
        Uncensored = 1L << 16,
        [FieldOption(label: "ReleaseAttributeCensored")]
        Censored = 1L << 17,
        [FieldOption(label: "ReleaseAttributeBatch")]
        Batch = 1L << 18,
        [FieldOption(label: "ReleaseAttributeRemux")]
        Remux = 1L << 19,
        [FieldOption(label: "ReleaseAttributeWebService")]
        WebService = 1L << 20
    }

    public static class AnimeReleaseAttributeParser
    {
        private const RegexOptions Options = RegexOptions.Compiled | RegexOptions.IgnoreCase;

        // Short abbreviations (DA, HC, ASS, SSA, SRT) are upper case only so ordinary title words do not match
        private static readonly Regex DualAudioRegex = new(@"\bdual[\s._-]?audio\b|\b(?-i:DA)\b", Options);
        private static readonly Regex MultiAudioRegex = new(@"\bmulti[\s._-]?audio\b", Options);
        private static readonly Regex DubRegex = new(@"\b(?:eng(?:lish)?[\s._-]?dub(?:bed)?|dub[\s._-]?only)\b", Options);
        private static readonly Regex JapaneseAudioRegex = new(@"\b(?:jap(?:anese)?|jpn)[\s._-]?audio\b", Options);
        private static readonly Regex EnglishAudioRegex = new(@"\beng(?:lish)?[\s._-]?audio\b", Options);
        private static readonly Regex HardsubsRegex = new(@"\bhard[\s._-]?subs?\b|\b(?-i:HC)\b", Options);
        private static readonly Regex SoftsubsRegex = new(@"\bsoft[\s._-]?subs?\b", Options);
        private static readonly Regex AssRegex = new(@"\b(?-i:ASS|SSA)\b", Options);
        private static readonly Regex SrtRegex = new(@"\b(?-i:SRT)\b", Options);
        private static readonly Regex MultiSubsRegex = new(@"\bmulti[\s._-]?subs?\b", Options);
        private static readonly Regex TenBitRegex = new(@"\b(?:10[\s._-]?bit|Hi10P?)\b", Options);
        private static readonly Regex HevcRegex = new(@"\b(?:HEVC|x265|H[\s.]?265)\b", Options);
        private static readonly Regex Av1Regex = new(@"\bAV1\b", Options);
        private static readonly Regex MiniRegex = new(@"\b(?:mini|tiny)\b", Options);
        private static readonly Regex UncensoredRegex = new(@"\buncen(?:sored)?\b", Options);
        private static readonly Regex CensoredRegex = new(@"\bcensored\b", Options);

        // A range needs spaceless digits and an end above the start, so "[Group] 009-1 - 01" is not a batch
        private static readonly Regex BatchWordRegex = new(@"\b(?:batch|complete)\b", Options);
        private static readonly Regex RangeRegex = new(@"(?<![\w.-])(?<start>\d{1,4})[~-](?<end>\d{1,4})(?![\w.-])", Options);
        private static readonly Regex RemuxRegex = new(@"remux\b", Options);

        private static readonly Regex GroupPrefixRegex = new(@"^\s*\[(?<group>[^\]]+)\]", RegexOptions.Compiled);
        private static readonly Regex RawsGroupRegex = new(@"raws?$", Options);

        public static ReleaseAttribute Parse(string title, string releaseGroup)
        {
            var result = ReleaseAttribute.None;

            if (title.IsNullOrWhiteSpace())
            {
                return result;
            }

            var prefix = GroupPrefixRegex.Match(title);
            var webService = QualityParser.AnimeServiceRegex.IsMatch(title);
            var groupSignal = prefix.Success;
            var rawGroup = (releaseGroup.IsNotNullOrWhiteSpace() ? releaseGroup : prefix.Groups["group"].Value).Trim();
            var isRaw = RawsGroupRegex.IsMatch(rawGroup) && QualityParser.AnimeTvMarkerRegex.IsMatch(title);
            var dual = DualAudioRegex.IsMatch(title);
            var dub = DubRegex.IsMatch(title);
            var hardsubs = HardsubsRegex.IsMatch(title);
            var fansub = groupSignal && !webService && !isRaw;

            result = Flag(result, ReleaseAttribute.DualAudio, dual);
            result = Flag(result, ReleaseAttribute.MultiAudio, MultiAudioRegex.IsMatch(title));
            result = Flag(result, ReleaseAttribute.DubOnly, dub && !dual);
            result = Flag(result, ReleaseAttribute.EnglishAudio, dub || EnglishAudioRegex.IsMatch(title));
            result = Flag(result, ReleaseAttribute.JapaneseAudio, JapaneseAudioRegex.IsMatch(title));
            result = Flag(result, ReleaseAttribute.Hardsubs, hardsubs);
            result = Flag(result, ReleaseAttribute.Softsubs, SoftsubsRegex.IsMatch(title) || ((fansub || webService) && !hardsubs));
            result = Flag(result, ReleaseAttribute.AssSubs, AssRegex.IsMatch(title));
            result = Flag(result, ReleaseAttribute.SrtSubs, SrtRegex.IsMatch(title));
            result = Flag(result, ReleaseAttribute.MultiSubs, MultiSubsRegex.IsMatch(title));
            result = Flag(result, ReleaseAttribute.OfficialSubs, webService && !groupSignal);
            result = Flag(result, ReleaseAttribute.Fansub, fansub);
            result = Flag(result, ReleaseAttribute.TenBit, TenBitRegex.IsMatch(title));
            result = Flag(result, ReleaseAttribute.Hevc, HevcRegex.IsMatch(title));
            result = Flag(result, ReleaseAttribute.Av1, Av1Regex.IsMatch(title));
            result = Flag(result, ReleaseAttribute.MiniEncode, MiniRegex.IsMatch(title));
            result = Flag(result, ReleaseAttribute.Uncensored, UncensoredRegex.IsMatch(title));
            result = Flag(result, ReleaseAttribute.Censored, CensoredRegex.IsMatch(title));
            result = Flag(result, ReleaseAttribute.Batch, IsBatch(title));
            result = Flag(result, ReleaseAttribute.Remux, RemuxRegex.IsMatch(title));
            result = Flag(result, ReleaseAttribute.WebService, webService);

            return result;
        }

        private static bool IsBatch(string title)
        {
            if (BatchWordRegex.IsMatch(title))
            {
                return true;
            }

            return RangeRegex.Matches(title).Any(m => int.Parse(m.Groups["end"].Value) > int.Parse(m.Groups["start"].Value));
        }

        public static List<ReleaseAttribute> ToList(this ReleaseAttribute attributes)
        {
            return Enum.GetValues<ReleaseAttribute>().Where(a => a != ReleaseAttribute.None && attributes.HasFlag(a)).ToList();
        }

        private static ReleaseAttribute Flag(ReleaseAttribute current, ReleaseAttribute flag, bool set)
        {
            return set ? current | flag : current;
        }
    }
}
