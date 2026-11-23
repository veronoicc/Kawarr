// Ported from Prowlarr's BakaBT definition (GPLv3).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using NzbDrone.Core.Parser.Model;

namespace NzbDrone.Core.Indexers.BakaBT
{
    // ponytail: regex over the result table; swap for a real HTML parser if BakaBT markup keeps shifting.
    public class BakaBTParser : IParseIndexerResponse
    {
        private static readonly Regex RowRegex = new(@"<tr[^>]*class=""torrent(?:_alt)?""[^>]*>(?<row>.*?)</tr>", RegexOptions.Compiled | RegexOptions.Singleline | RegexOptions.IgnoreCase);
        private static readonly Regex TitleRegex = new(@"<a(?<attrs>[^>]*class=""(?:title|alt_title)""[^>]*)>(?<title>.*?)</a>", RegexOptions.Compiled | RegexOptions.Singleline | RegexOptions.IgnoreCase);
        private static readonly Regex HrefRegex = new(@"href=""(?<href>[^""]+)""", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex CategoryRegex = new(@"<td[^>]*class=""category""[^>]*>.*?<span[^>]*title=""(?<category>[^""]*)""", RegexOptions.Compiled | RegexOptions.Singleline | RegexOptions.IgnoreCase);
        private static readonly Regex PeersRegex = new(@"<td[^>]*class=""peers""[^>]*>(?<html>.*?)</td>", RegexOptions.Compiled | RegexOptions.Singleline | RegexOptions.IgnoreCase);
        private static readonly Regex PeerLinkRegex = new(@"<a[^>]*href=""(?<href>[^""]+)""[^>]*>(?<count>[^<]*)</a>", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex SizeRegex = new(@"<td[^>]*class=""size""[^>]*>(?<size>.*?)</td>", RegexOptions.Compiled | RegexOptions.Singleline | RegexOptions.IgnoreCase);
        private static readonly Regex AddedRegex = new(@"<td[^>]*class=""added""[^>]*>(?<added>.*?)</td>", RegexOptions.Compiled | RegexOptions.Singleline | RegexOptions.IgnoreCase);
        private static readonly Regex TagRegex = new(@"<[^>]+>", RegexOptions.Compiled);

        // Anime content only; the tracker also lists manga, music, live action...
        private static readonly string[] AnimeCategories = { "Anime Series", "OVA", "Anime Movie" };

        private readonly BakaBTSettings _settings;

        public BakaBTParser(BakaBTSettings settings)
        {
            _settings = settings;
        }

        public IList<ReleaseInfo> ParseResponse(IndexerResponse indexerResponse)
        {
            var baseUrl = _settings.BaseUrl.TrimEnd('/');
            var releases = new List<ReleaseInfo>();
            string currentCategory = null;

            foreach (Match rowMatch in RowRegex.Matches(indexerResponse.Content))
            {
                var row = rowMatch.Groups["row"].Value;

                // torrent_alt rows carry no category of their own: inherit the previous row's
                var category = CategoryRegex.Match(row).Groups["category"].Value;

                if (category.Length > 0)
                {
                    currentCategory = category;
                }

                if (currentCategory != null && !AnimeCategories.Contains(currentCategory))
                {
                    continue;
                }

                if (_settings.FreeleechOnly && !row.Contains("freeleech"))
                {
                    continue;
                }

                var titleMatch = TitleRegex.Match(row);
                var peers = PeersRegex.Match(row);

                if (!titleMatch.Success || !peers.Success)
                {
                    continue;
                }

                var peerLinks = PeerLinkRegex.Matches(peers.Groups["html"].Value);

                if (peerLinks.Count < 2)
                {
                    continue;
                }

                var infoUrl = baseUrl + HrefRegex.Match(titleMatch.Groups["attrs"].Value).Groups["href"].Value;
                var downloadUrl = baseUrl + peerLinks[0].Groups["href"].Value;
                var seeders = ParseInt(peerLinks[0].Groups["count"].Value);
                var size = RssParser.ParseSize(Text(SizeRegex.Match(row).Groups["size"].Value), true);
                if (!TryParseDate(Text(AddedRegex.Match(row).Groups["added"].Value), out var published))
                {
                    continue;
                }

                foreach (var title in GetTitles(Text(titleMatch.Groups["title"].Value)))
                {
                    releases.Add(new TorrentInfo
                    {
                        Title = title,
                        Guid = infoUrl,
                        InfoUrl = infoUrl,
                        DownloadUrl = downloadUrl,
                        Size = size,
                        PublishDate = published,
                        Seeders = seeders,
                        Peers = seeders + ParseInt(peerLinks[1].Groups["count"].Value)
                    });
                }
            }

            return releases;
        }

        // "Romaji | English (2010) [BD]" -> one release per title (English only unless AddRomajiTitle)
        private IEnumerable<string> GetTitles(string title)
        {
            var split = title.IndexOfAny(new[] { '(', '[' });
            split = split < 0 ? title.Length : split;

            var names = title[..split].Split(" | ", StringSplitOptions.RemoveEmptyEntries);
            var releaseInfo = title[split..];

            if (names.Length > 1 && !_settings.AddRomajiTitle)
            {
                names = names.Skip(1).ToArray();
            }

            return names.Select(n => (n + releaseInfo).Trim());
        }

        private static string Text(string html)
        {
            return WebUtility.HtmlDecode(TagRegex.Replace(html, string.Empty)).Trim();
        }

        private static int ParseInt(string value)
        {
            return int.TryParse(value.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var result) ? result : 0;
        }

        // "22 Jul '15", "today", "yesterday"
        private static bool TryParseDate(string added, out DateTime date)
        {
            if (string.Equals(added, "today", StringComparison.OrdinalIgnoreCase))
            {
                date = DateTime.UtcNow;
                return true;
            }

            if (string.Equals(added, "yesterday", StringComparison.OrdinalIgnoreCase))
            {
                date = DateTime.UtcNow.AddDays(-1);
                return true;
            }

            return DateTime.TryParseExact(added.Replace("'", string.Empty), "d MMM yy", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out date);
        }
    }
}
