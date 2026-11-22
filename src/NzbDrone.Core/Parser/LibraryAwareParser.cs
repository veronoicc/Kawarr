using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using NLog;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Franchises;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.Parser
{
    public interface ILibraryAwareParser
    {
        // Null when no library alias starts the title; the caller then falls back to Parser.ParseTitle.
        ParsedEpisodeInfo ParseWithLibrary(string title);
    }

    // Matches the title against the aliases of the entries in the library first and only reads numbers from what follows,
    // so titles with digits ("86", "Mob Psycho 100") or punctuation ("Steins;Gate 0", "Re:Zero ...") parse correctly.
    public class LibraryAwareParser : ILibraryAwareParser
    {
        private static readonly Regex GroupRegex = new(@"^\s*\[(?<group>[^\]]+)\][\s._-]*", RegexOptions.Compiled);
        private static readonly Regex HashRegex = new(@"[(\[](?<hash>[0-9A-F]{8})[)\]]\s*$", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex DualTitleRegex = new(@"^(?<left>.+?)\s+[|/]\s+(?<right>.+)$", RegexOptions.Compiled);
        private static readonly Regex NumberedTitleStartRegex = new(@"\s-\s(?=\d)", RegexOptions.Compiled);

        private static readonly Regex SeasonEpisodeRegex = new(@"^[\s._-]*S(?<season>\d{1,2})[-_. ]?E(?<episode>\d{1,4})(?:-?E?(?<last>\d{1,4}))?(?:\s*v\d)?(?![A-Za-z0-9])", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        // AniDB special numbering written after a dash: "- S1" (specials), "- C1" (credits), "- T1" (trailers), "- P1" (parodies), "- O1" (other)
        private static readonly Regex SpecialEpisodeRegex = new(@"^[\s._]*-[\s._]*(?<kind>[SCTPO])(?<number>[1-9]\d{0,2})(?:\s*v\d)?(?![A-Za-z0-9])", RegexOptions.Compiled);
        private static readonly Regex ParenRangeRegex = new(@"^\s*\(\s*(?<first>\d{1,4})\s*-\s*(?<last>\d{1,4})\s*\)(?![A-Za-z0-9])", RegexOptions.Compiled);
        private static readonly Regex AbsoluteRegex = new(@"^(?<prefix>[\s._-]*)(?:#|E(?:p(?:isode)?)?[\s._]*)?(?<first>\d{1,4}(?:\.\d)?)(?:\s*[-~]\s*(?<last>\d{1,4}))?(?:\s*v\d)?(?![A-Za-z0-9])", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex MultiSeasonRegex = new(@"^[\s._-]*S(?<first>\d{1,2})-S?(?<last>\d{1,2})(?![A-Za-z0-9])", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex AmbiguousNextNumberRegex = new(@"^\s+-\s+\d", RegexOptions.Compiled);

        private static readonly Regex BracketGroupRegex = new(@"\[[^\]]*\]|\([^)]*\)|\{[^}]*\}", RegexOptions.Compiled);
        private static readonly Regex SeparatorRegex = new(@"^[\s._+-]+", RegexOptions.Compiled);
        private static readonly Regex BatchStartRegex = new(@"^(?:batch|complete|collection)(?![a-z])", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex MetadataStartRegex = new(@"^(?:\d{3,4}[pi]|[248]k|bd|bdrip|bdremux|blu-?ray|remux|web|web-?dl|webrip|dvd|dvdrip|hdtv|tv|x26[45]|h\.?26[45]|hevc|avc|av1|aac|flac|ac3|dts|opus|10bit|hi10p?|8bit|dual|multi|uncensored|uncut|repack|proper|(?:19|20)\d\d)(?![a-z])", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex ExtrasStartRegex = new(@"^(?:animated|commentary|extras?|bonus|soundtrack|ost|making|behind)(?![a-z])", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private readonly IAnimeTitleIndex _titleIndex;
        private readonly Logger _logger;

        public LibraryAwareParser(IAnimeTitleIndex titleIndex, Logger logger)
        {
            _titleIndex = titleIndex;
            _logger = logger;
        }

        public ParsedEpisodeInfo ParseWithLibrary(string title)
        {
            if (title.IsNullOrWhiteSpace())
            {
                return null;
            }

            var releaseTitle = Parser.RemoveFileExtension(title).Trim();
            var groupMatch = GroupRegex.Match(releaseTitle);

            // A leading [Group] is the release group unless the alias itself is bracketed ("[推しの子] - 11"), so try without it too
            if (groupMatch.Success)
            {
                var info = Parse(title, releaseTitle, groupMatch.Groups["group"].Value, releaseTitle.Substring(groupMatch.Length), null);

                if (info != null)
                {
                    return info;
                }
            }

            return Parse(title, releaseTitle, null, releaseTitle, null);
        }

        private ParsedEpisodeInfo Parse(string title, string releaseTitle, string group, string text, int? forcedOrdinal)
        {
            var candidates = SplitDualTitle(text)
                .Select(t => (Text: t, Match: _titleIndex.FindLongestPrefix(t)))
                .ToList();

            var primaryIndex = candidates.FindIndex(c => c.Match != null);

            if (primaryIndex < 0)
            {
                // "Zoku Title" is the second season of "Title"
                return forcedOrdinal == null && Parser.TryMatchLeadingZoku(text, out var rest)
                    ? Parse(title, releaseTitle, group, rest, 2)
                    : null;
            }

            var primary = candidates[primaryIndex].Match;

            // Numbers follow the alias; with a "Native | English - 05" title they follow whichever half carries them
            var remainders = candidates.Skip(primaryIndex)
                                       .Select(c => c.Match != null ? c.Text.Substring(c.Match.EndIndex) : AfterUnknownTitle(c.Text))
                                       .ToList();

            var primaryRemainder = remainders[0];

            if (forcedOrdinal == null)
            {
                foreach (var remainder in remainders)
                {
                    var info = CreateInfo(title, releaseTitle, group, SeriesTitleOf(primary), remainder);

                    if (TryParseNumbers(remainder, info))
                    {
                        return info;
                    }
                }
            }

            var ordinal = forcedOrdinal;
            var isFinal = false;
            var length = 0;

            if (ordinal != null || Parser.TryMatchSeasonIndicatorPrefix(primaryRemainder, out ordinal, out isFinal, out length))
            {
                return ParseSeasonIndicatorRemainder(title, releaseTitle, group, primary, primaryRemainder, ordinal, isFinal, length);
            }

            return ParseWithoutNumbers(title, releaseTitle, group, primary, primaryRemainder);
        }

        // "Title 2nd Season - 05": the Nth entry of the franchise's main story owns the numbers, which are then local to that entry
        private ParsedEpisodeInfo ParseSeasonIndicatorRemainder(string title, string releaseTitle, string group, TitleMatch primary, string remainder, int? ordinal, bool isFinal, int length)
        {
            var tail = remainder.Substring(length);
            var indicator = remainder.Substring(0, length).Trim();
            var targetTitle = ResolveMainStoryTitle(primary, ordinal, isFinal);
            var resolved = targetTitle != null;

            if (!resolved)
            {
                // Never fall back to the matched entry: the sibling is not in the library and must not receive its episodes
                _logger.Debug("Season indicator '{0}' of {1} does not resolve to an entry in the library", indicator, primary.Text);

                if (ordinal == null)
                {
                    // "Final season" of nothing known: leave it to the regular parser
                    return null;
                }
            }

            var seriesTitle = targetTitle ?? $"{primary.Text} {indicator}";
            var info = CreateInfo(title, releaseTitle, group, seriesTitle, tail);

            if (TryParseNumbers(tail, info))
            {
                // Numbers after the indicator are local to the entry the indicator names
                if (info.AbsoluteEpisodeNumbers.Any())
                {
                    info.EpisodeNumbers = info.AbsoluteEpisodeNumbers;
                    info.AbsoluteEpisodeNumbers = Array.Empty<int>();
                    info.SeasonNumbers = [resolved ? 1 : ordinal.Value];
                }

                return info;
            }

            var withoutNumbers = ParseWithoutNumbers(title, releaseTitle, group, primary, tail);

            if (withoutNumbers == null)
            {
                return null;
            }

            withoutNumbers.SeriesTitle = seriesTitle;
            withoutNumbers.SeriesTitleInfo = new SeriesTitleInfo { Title = seriesTitle, TitleWithoutYear = seriesTitle };

            // An unresolved indicator keeps its own season number, it is never turned into season 1 of the matched entry
            withoutNumbers.SeasonNumbers = [resolved ? 1 : ordinal.Value];

            return withoutNumbers;
        }

        // A release that names an entry but no episode is the whole entry, or an extra when it says so
        private ParsedEpisodeInfo ParseWithoutNumbers(string title, string releaseTitle, string group, TitleMatch primary, string remainder)
        {
            var rest = SeparatorRegex.Replace(BracketGroupRegex.Replace(remainder, " ").Trim(), string.Empty).Trim();
            var isExtra = ExtrasStartRegex.IsMatch(rest);

            if (rest.Length > 0 && !isExtra && !BatchStartRegex.IsMatch(rest) && !MetadataStartRegex.IsMatch(rest))
            {
                // Some other words follow the alias, probably another title that merely starts with it
                return null;
            }

            var info = CreateInfo(title, releaseTitle, group, SeriesTitleOf(primary), remainder);

            // An extra names the entry but is not its episodes, so it is never a full season and maps to nothing
            info.FullSeason = !isExtra;
            info.SeasonNumbers = [1];
            info.IsSeasonExtra = isExtra;

            return info;
        }

        private ParsedEpisodeInfo CreateInfo(string title, string releaseTitle, string group, string seriesTitle, string remainder)
        {
            var hash = HashRegex.Match(releaseTitle);

            return new ParsedEpisodeInfo
            {
                ReleaseTitle = releaseTitle,
                SeriesTitle = seriesTitle,
                SeriesTitleInfo = new SeriesTitleInfo { Title = seriesTitle, TitleWithoutYear = seriesTitle },
                SeasonNumbers = [0],
                Quality = QualityParser.ParseQuality(title),
                Languages = LanguageParser.ParseLanguages(remainder),
                ReleaseGroup = group ?? ReleaseGroupParser.ParseReleaseGroup(releaseTitle),
                ReleaseHash = hash.Success ? hash.Groups["hash"].Value : string.Empty,
                ReleaseTokens = remainder
            };
        }

        private static bool TryParseNumbers(string remainder, ParsedEpisodeInfo info)
        {
            var match = SeasonEpisodeRegex.Match(remainder);

            if (match.Success)
            {
                var first = int.Parse(match.Groups["episode"].Value);
                var last = match.Groups["last"].Success ? int.Parse(match.Groups["last"].Value) : first;

                if (last < first)
                {
                    return false;
                }

                info.SeasonNumbers = [int.Parse(match.Groups["season"].Value)];
                info.EpisodeNumbers = Enumerable.Range(first, last - first + 1).ToArray();

                return true;
            }

            match = SpecialEpisodeRegex.Match(remainder);

            if (match.Success)
            {
                var type = "SCTPO".IndexOf(match.Groups["kind"].Value[0]) + 2;
                var (season, episode) = AniDbEpisodeNumbering.FromEpNo(match.Groups["kind"].Value + match.Groups["number"].Value, type);

                info.SeasonNumbers = [season];
                info.EpisodeNumbers = [episode];
                info.Special = true;

                return true;
            }

            match = ParenRangeRegex.Match(remainder);

            if (match.Success)
            {
                return TrySetAbsoluteRange(info, int.Parse(match.Groups["first"].Value), int.Parse(match.Groups["last"].Value));
            }

            match = AbsoluteRegex.Match(remainder);

            if (match.Success)
            {
                var number = match.Groups["first"].Value;
                var spaced = match.Groups["last"].Success && Regex.IsMatch(match.Value, @"\s[-~]|[-~]\s");

                // "Title 2 - 05" is a title ending in a number followed by an episode, not episode 2: leave it to the regex parser
                if (!match.Groups["prefix"].Value.Any(c => c is '-' or '_' or '.') &&
                    (AmbiguousNextNumberRegex.IsMatch(remainder.AsSpan(match.Groups["first"].Index + number.Length)) || spaced))
                {
                    return false;
                }

                if (number.Contains('.'))
                {
                    if (match.Groups["last"].Success)
                    {
                        return false;
                    }

                    info.SpecialAbsoluteEpisodeNumbers = [decimal.Parse(number, System.Globalization.CultureInfo.InvariantCulture)];
                    info.Special = true;

                    return true;
                }

                var firstNumber = int.Parse(number);

                return TrySetAbsoluteRange(info, firstNumber, match.Groups["last"].Success ? int.Parse(match.Groups["last"].Value) : firstNumber);
            }

            match = MultiSeasonRegex.Match(remainder);

            if (match.Success)
            {
                var first = int.Parse(match.Groups["first"].Value);
                var last = int.Parse(match.Groups["last"].Value);

                if (last <= first)
                {
                    return false;
                }

                info.SeasonNumbers = Enumerable.Range(first, last - first + 1).ToList();
                info.FullSeason = true;

                return true;
            }

            return false;
        }

        private static bool TrySetAbsoluteRange(ParsedEpisodeInfo info, int first, int last)
        {
            if (last < first)
            {
                return false;
            }

            info.AbsoluteEpisodeNumbers = Enumerable.Range(first, last - first + 1).ToArray();

            return true;
        }

        private static List<string> SplitDualTitle(string text)
        {
            var match = DualTitleRegex.Match(text);

            if (match.Success)
            {
                var left = match.Groups["left"].Value;
                var right = match.Groups["right"].Value;

                if (left.Trim().Length >= 3 && right.Trim().Length >= 3 && !decimal.TryParse(right.Trim(), out _))
                {
                    return [left, right];
                }
            }

            return [text];
        }

        // A half that matched no alias still carries the episode number after " - "
        private static string AfterUnknownTitle(string text)
        {
            var match = NumberedTitleStartRegex.Match(text);

            return match.Success ? text.Substring(match.Index) : string.Empty;
        }

        private static string SeriesTitleOf(TitleMatch match)
        {
            // Several entries sharing the alias stay ambiguous: the caller resolves the alias text itself
            return match.Entries.Select(e => e.SeriesId).Distinct().Count() == 1 ? match.Entries[0].Title : match.Text.Trim();
        }

        private string ResolveMainStoryTitle(TitleMatch match, int? ordinal, bool isFinal)
        {
            var franchiseIds = match.Entries.Select(e => e.FranchiseId).Distinct().ToList();

            if (franchiseIds.Count == 1)
            {
                // Cached snapshot data only: no franchise walk, AniDB fetch or DB write while parsing a release title
                var chain = _titleIndex.GetMainStoryChain(franchiseIds[0]) ?? new List<MainStoryEntry>();
                var target = isFinal ? chain.LastOrDefault() : chain.ElementAtOrDefault((ordinal ?? 0) - 1);

                if (target != null)
                {
                    return target.SeriesId.HasValue ? _titleIndex.GetSeriesTitle(target.SeriesId.Value) : null;
                }
            }

            // The first season of an entry outside the main story chain (OVA, movie) is the entry itself
            return ordinal == 1 && match.Entries.Select(e => e.SeriesId).Distinct().Count() == 1 ? match.Entries[0].Title : null;
        }
    }
}
