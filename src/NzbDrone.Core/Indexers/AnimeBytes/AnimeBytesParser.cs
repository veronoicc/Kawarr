// Ported from Prowlarr's AnimeBytes definition (GPLv3).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using NzbDrone.Common;
using NzbDrone.Common.Extensions;
using NzbDrone.Common.Http;
using NzbDrone.Core.Indexers.Exceptions;
using NzbDrone.Core.Parser.Model;

namespace NzbDrone.Core.Indexers.AnimeBytes
{
    public class AnimeBytesParser : IParseIndexerResponse
    {
        private static readonly HashSet<string> RemuxResolutions = new(StringComparer.OrdinalIgnoreCase) { "1080i", "1080p", "2160p", "4K" };
        private static readonly string[] ReleaseGroupProperties = { "Softsubs", "Hardsubs", "RAW", "Translated" };
        private static readonly string[] PropertiesSeparator = { " | ", " / " };
        private static readonly string[] ExcludedExtensions = { ".mka", ".mds", ".md5", ".nfo", ".sfv", ".ass", ".mks", ".srt", ".ssa", ".sup", ".jpeg", ".jpg", ".png", ".otf", ".ttf" };
        private static readonly Regex EpisodeRegex = new(@"^Episode (\d+)$", RegexOptions.Compiled);
        private static readonly Regex H265Regex = new(@"\bH\.?265\b", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex H264Regex = new(@"\bH\.?264\b", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex SpacesRegex = new(@"\s{2,}", RegexOptions.Compiled);

        private readonly AnimeBytesSettings _settings;

        public AnimeBytesParser(AnimeBytesSettings settings)
        {
            _settings = settings;
        }

        public IList<ReleaseInfo> ParseResponse(IndexerResponse indexerResponse)
        {
            if (indexerResponse.HttpResponse.StatusCode != HttpStatusCode.OK)
            {
                throw new IndexerException(indexerResponse, "Unexpected response status {0} code from indexer request", indexerResponse.HttpResponse.StatusCode);
            }

            if (indexerResponse.HttpResponse.Headers.ContentType?.Contains(HttpAccept.Json.Value) != true)
            {
                throw new IndexerException(indexerResponse, "Unexpected response header {0} from indexer request, expected {1}", indexerResponse.HttpResponse.Headers.ContentType, HttpAccept.Json.Value);
            }

            var response = JsonConvert.DeserializeObject<AnimeBytesResponse>(indexerResponse.Content);

            if (response.Error.IsNotNullOrWhiteSpace())
            {
                throw new IndexerException(indexerResponse, "Unexpected response from indexer request: {0}", response.Error);
            }

            var releases = new List<ReleaseInfo>();

            foreach (var group in response.Groups ?? new List<AnimeBytesGroup>())
            {
                // Non-anime (manga, music, games)
                if (group.CategoryName != "Anime")
                {
                    continue;
                }

                var mainTitle = group.SeriesName.IsNotNullOrWhiteSpace() ? group.SeriesName : WebUtility.HtmlDecode(group.FullName);
                var titles = GetTitles(group, mainTitle);

                foreach (var torrent in group.Torrents ?? new List<AnimeBytesTorrent>())
                {
                    if (_settings.FreeleechOnly && torrent.RawDownMultiplier != 0)
                    {
                        continue;
                    }

                    AddTorrent(releases, group, torrent, titles);
                }
            }

            return releases.OrderByDescending(r => r.PublishDate).ToList();
        }

        private List<string> GetTitles(AnimeBytesGroup group, string mainTitle)
        {
            var titles = new List<string> { mainTitle };

            if (group.Synonyms == null)
            {
                return titles;
            }

            if (_settings.AddJapaneseTitle && group.Synonyms.TryGetValue("Japanese", out var japanese))
            {
                titles.Add(japanese);
            }

            if (_settings.AddRomajiTitle && group.Synonyms.TryGetValue("Romaji", out var romaji))
            {
                titles.Add(romaji);
            }

            if (_settings.AddAlternativeTitle && group.Synonyms.TryGetValue("Alternative", out var alternative) && alternative.IsNotNullOrWhiteSpace())
            {
                titles.AddRange(alternative.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries));
            }

            return titles.Where(t => t.IsNotNullOrWhiteSpace()).Select(t => t.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        private void AddTorrent(List<ReleaseInfo> releases, AnimeBytesGroup group, AnimeBytesTorrent torrent, List<string> titles)
        {
            var properties = WebUtility.HtmlDecode(torrent.Property ?? string.Empty)
                .Split(PropertiesSeparator, StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                .Where(p => !p.ContainsIgnoreCase("Freeleech"))
                .Distinct()
                .ToList();

            var isDisc = properties.Any(p => p == "RAW" || p.StartsWith("M2TS", StringComparison.Ordinal) || p.StartsWith("ISO", StringComparison.Ordinal));

            if (_settings.ExcludeRaw && isDisc)
            {
                return;
            }

            var files = torrent.Files ?? new List<AnimeBytesFile>();
            var hasRemux = files.Any(f => f.FileName.ContainsIgnoreCase("Remux"));

            properties = properties.Select(p =>
            {
                if (isDisc)
                {
                    p = H264Regex.Replace(H265Regex.Replace(p, "HEVC"), "AVC");
                }

                return hasRemux && RemuxResolutions.ContainsIgnoreCase(p) ? p + " Remux" : p;
            }).ToList();

            if (torrent.Link == null || !DateTime.TryParseExact(torrent.UploadTime, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var publishDate))
            {
                return;
            }

            var infoUrl = $"{_settings.BaseUrl.TrimEnd('/')}/torrent/{torrent.Id}/group";
            var year = group.Year.GetValueOrDefault();
            var isMovie = group.GroupName is "Movie" or "Live Action Movie";

            TorrentInfo Create(string title, string suffix)
            {
                return new TorrentInfo
                {
                    Title = title,
                    Guid = $"{infoUrl}?nh={HashUtil.CalculateCrc(suffix)}",
                    InfoUrl = infoUrl,
                    DownloadUrl = torrent.Link.AbsoluteUri,
                    PublishDate = publishDate,
                    Size = torrent.Size,
                    Seeders = torrent.Seeders,
                    Peers = torrent.Seeders + torrent.Leechers
                };
            }

            if (_settings.UseFilenameForSingleEpisodes)
            {
                var candidates = files.Count > 1
                    ? files.Where(f => !ExcludedExtensions.ContainsIgnoreCase(Path.GetExtension(f.FileName))).ToList()
                    : files;

                if (candidates.Count == 1)
                {
                    releases.Add(Create(candidates[0].FileName, candidates[0].FileName));
                }
            }

            var edition = WebUtility.HtmlDecode(torrent.EditionData?.EditionTitle ?? string.Empty).Trim();
            var episode = EpisodeRegex.Match(edition);

            // "Episode N" becomes " - NN"; other editions ("Episode 1-12", "Season 2", "Blu-ray") are kept verbatim so ranges survive
            var releaseInfo = episode.Success && int.TryParse(episode.Groups[1].Value, out var episodeNumber) ? $"- {episodeNumber:00}" : edition;

            // No release name is available: build one from the group's own tags, e.g. "Softsubs (Group)" -> "[Group] "
            var tag = properties.LastOrDefault(p => ReleaseGroupProperties.Any(p.StartsWithIgnoreCase) && p.Contains('(') && p.Contains(')'));
            var releaseGroup = tag == null ? string.Empty : $"[{tag[(tag.IndexOf('(') + 1)..tag.IndexOf(')')]}] ";
            var infoString = properties.Select(p => $"[{p}]").Join(string.Empty);
            var yearInTitle = year > 0 && files.Any(f => f.FileName.Contains(year.ToString()));

            foreach (var title in titles)
            {
                var releaseTitle = isMovie
                    ? $"{releaseGroup}{title} {year} {infoString}"
                    : $"{releaseGroup}{title}{(yearInTitle ? $" {year}" : string.Empty)} {releaseInfo} {infoString}";

                releases.Add(Create(SpacesRegex.Replace(releaseTitle, " ").Trim(), title));
            }
        }
    }

    public class AnimeBytesResponse
    {
        public string Error { get; set; }
        public List<AnimeBytesGroup> Groups { get; set; }
    }

    public class AnimeBytesGroup
    {
        public string CategoryName { get; set; }
        public string FullName { get; set; }
        public string GroupName { get; set; }
        public string SeriesName { get; set; }
        public int? Year { get; set; }

        [JsonProperty("SynonymnsV2")]
        public Dictionary<string, string> Synonyms { get; set; }

        public List<AnimeBytesTorrent> Torrents { get; set; }
    }

    public class AnimeBytesTorrent
    {
        public long Id { get; set; }
        public AnimeBytesEditionData EditionData { get; set; }
        public double RawDownMultiplier { get; set; }
        public Uri Link { get; set; }
        public string Property { get; set; }
        public int Seeders { get; set; }
        public int Leechers { get; set; }
        public long Size { get; set; }

        [JsonProperty("FileList")]
        public List<AnimeBytesFile> Files { get; set; }

        public string UploadTime { get; set; }
    }

    public class AnimeBytesFile
    {
        [JsonProperty("filename")]
        public string FileName { get; set; }
    }

    public class AnimeBytesEditionData
    {
        public string EditionTitle { get; set; }
    }
}
