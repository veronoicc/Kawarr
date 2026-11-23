// Ported from Prowlarr's SubsPlease definition (GPLv3).
using System;
using System.Collections.Generic;
using System.Net;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Indexers.Exceptions;
using NzbDrone.Core.Parser.Model;

namespace NzbDrone.Core.Indexers.SubsPlease
{
    public class SubsPleaseParser : IParseIndexerResponse
    {
        private static readonly Regex SizeRegex = new(@"&xl=(?<size>\d+)", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private readonly SubsPleaseSettings _settings;

        public SubsPleaseParser(SubsPleaseSettings settings)
        {
            _settings = settings;
        }

        public IList<ReleaseInfo> ParseResponse(IndexerResponse indexerResponse)
        {
            if (indexerResponse.HttpResponse.StatusCode != HttpStatusCode.OK)
            {
                throw new IndexerException(indexerResponse, "Unexpected response status {0} code from indexer request", indexerResponse.HttpResponse.StatusCode);
            }

            // No results: the API returns an empty array (or nothing) instead of an object
            if (string.IsNullOrWhiteSpace(indexerResponse.Content) || indexerResponse.Content.Trim() == "[]")
            {
                return Array.Empty<ReleaseInfo>();
            }

            var shows = JsonConvert.DeserializeObject<Dictionary<string, SubsPleaseRelease>>(indexerResponse.Content);
            var baseUrl = _settings.BaseUrl.TrimEnd('/');
            var releases = new List<ReleaseInfo>();

            foreach (var show in shows.Values)
            {
                foreach (var download in show.Downloads ?? Array.Empty<SubsPleaseDownload>())
                {
                    releases.Add(new TorrentInfo
                    {
                        // Ex: [SubsPlease] Shingeki no Kyojin (The Final Season) - 64 (1080p)
                        Title = $"[SubsPlease] {show.Show} - {show.Episode} ({download.Resolution}p)",
                        Guid = download.Magnet,
                        DownloadUrl = download.Magnet,
                        MagnetUrl = download.Magnet,
                        InfoHash = MagnetInfoHash.TryGet(download.Magnet),
                        InfoUrl = $"{baseUrl}/shows/{show.Page}/",
                        Size = GetSize(download),
                        PublishDate = show.ReleaseDate.UtcDateTime,

                        // The API has no swarm information; a nominal swarm keeps releases above the minimum seeders
                        Seeders = 1,
                        Peers = 2
                    });
                }
            }

            return releases;
        }

        private static long GetSize(SubsPleaseDownload download)
        {
            if (download.Magnet.IsNotNullOrWhiteSpace())
            {
                var match = SizeRegex.Match(download.Magnet);

                if (match.Success && long.TryParse(match.Groups["size"].Value, out var size) && size > 0)
                {
                    return size;
                }
            }

            // The API doesn't expose the file size; estimate from the resolution
            return download.Resolution switch
            {
                "1080" => 1.3.Gigabytes(),
                "720" => 700.Megabytes(),
                "480" => 350.Megabytes(),
                _ => 1.Gigabytes()
            };
        }
    }

    public class SubsPleaseRelease
    {
        [JsonProperty("release_date")]
        public DateTimeOffset ReleaseDate { get; set; }

        public string Show { get; set; }
        public string Episode { get; set; }
        public string Page { get; set; }
        public SubsPleaseDownload[] Downloads { get; set; }
    }

    public class SubsPleaseDownload
    {
        [JsonProperty("res")]
        public string Resolution { get; set; }

        public string Magnet { get; set; }
    }
}
