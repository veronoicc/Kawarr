using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using NzbDrone.Core.Indexers.Exceptions;
using NzbDrone.Core.Parser.Model;

namespace NzbDrone.Core.Indexers.Anidex
{
    // ponytail: regex over the result table; swap for a real HTML parser if Anidex markup keeps shifting.
    public class AnidexParser : IParseIndexerResponse
    {
        private static readonly Regex RowRegex = new(@"<tr[^>]*>(?<row>.*?)</tr>", RegexOptions.Compiled | RegexOptions.Singleline | RegexOptions.IgnoreCase);
        private static readonly Regex CellRegex = new(@"<td(?<attrs>[^>]*)>(?<html>.*?)</td>", RegexOptions.Compiled | RegexOptions.Singleline | RegexOptions.IgnoreCase);
        private static readonly Regex DownloadRegex = new(@"href=""(?<url>/dl/[^""]+)""", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex MagnetRegex = new(@"href=""(?<url>magnet:\?[^""]+)""", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex InfoRegex = new(@"<a[^>]*\shref=""(?<url>[^""]+)""", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex TitleAttrRegex = new(@"\stitle=""(?<title>[^""]*)""", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex TagRegex = new(@"<[^>]+>", RegexOptions.Compiled);

        private readonly AnidexSettings _settings;

        public AnidexParser(AnidexSettings settings)
        {
            _settings = settings;
        }

        public IList<ReleaseInfo> ParseResponse(IndexerResponse indexerResponse)
        {
            if (indexerResponse.HttpResponse.StatusCode != HttpStatusCode.OK)
            {
                throw new IndexerException(indexerResponse, "Anidex search returned unexpected result. Expected 200 OK but got {0}.", indexerResponse.HttpResponse.StatusCode);
            }

            var baseUrl = _settings.BaseUrl.TrimEnd('/');
            var releases = new List<ReleaseInfo>();

            foreach (Match rowMatch in RowRegex.Matches(indexerResponse.Content))
            {
                var row = rowMatch.Groups["row"].Value;
                var download = DownloadRegex.Match(row);
                var cells = CellRegex.Matches(row);

                // header and malformed rows have no download link
                if (!download.Success || cells.Count < 11)
                {
                    continue;
                }

                var titleCell = cells[2].Groups["html"].Value;
                var title = WebUtility.HtmlDecode(TitleAttrRegex.Match(titleCell).Groups["title"].Value).Trim();
                var infoUrl = baseUrl + InfoRegex.Match(titleCell).Groups["url"].Value;
                var magnet = WebUtility.HtmlDecode(MagnetRegex.Match(row).Groups["url"].Value);
                magnet = magnet.Length == 0 ? null : magnet;
                var seeders = ParseInt(cells[8]);

                releases.Add(new TorrentInfo
                {
                    Title = title,
                    Guid = infoUrl,
                    InfoUrl = infoUrl,
                    DownloadUrl = baseUrl + download.Groups["url"].Value,
                    MagnetUrl = magnet,
                    InfoHash = magnet == null ? null : MagnetInfoHash.TryGet(magnet),
                    Size = RssParser.ParseSize(Text(cells[6]), true),
                    PublishDate = ParseDate(TitleAttrRegex.Match(cells[7].Groups["attrs"].Value).Groups["title"].Value),
                    Seeders = seeders,
                    Peers = seeders + ParseInt(cells[9])
                });
            }

            return releases;
        }

        private static string Text(Match cell)
        {
            return WebUtility.HtmlDecode(TagRegex.Replace(cell.Groups["html"].Value, string.Empty)).Trim();
        }

        private static int ParseInt(Match cell)
        {
            return int.TryParse(Text(cell), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : 0;
        }

        private static DateTime ParseDate(string value)
        {
            return DateTime.ParseExact(value.Trim(), "yyyy-MM-dd HH:mm:ss 'UTC'", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);
        }
    }
}
