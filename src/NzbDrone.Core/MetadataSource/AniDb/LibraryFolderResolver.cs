using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.Parser;

namespace NzbDrone.Core.MetadataSource.AniDb
{
    public interface ILibraryFolderResolver
    {
        // AniDB ids of the entries whose title matches (exactly, after cleaning) the series title of a video file in the folder; most files first.
        List<int> ResolveAniDbIds(string folder);
    }

    public class LibraryFolderResolver : ILibraryFolderResolver
    {
        private static readonly Regex AniDbIdRegex = new Regex(@"\banidb[-:\s]?(?<id>\d+)\b", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex GroupRegex = new Regex(@"\[[^\]]*\]|\([^)]*\)", RegexOptions.Compiled);
        private static readonly Regex QualityRegex = new Regex(@"\b(?:480p|720p|1080p|2160p|4k|bd(?:rip|mux)?|blu-?ray|web-?(?:dl|rip)|remux|hevc|x26[45]|h\.?26[45]|av1|10-?bit|flac|aac|dual[\s._-]?audio|batch|complete)\b", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private readonly IDiskScanService _diskScanService;
        private readonly IAniDbTitlesService _titles;

        public LibraryFolderResolver(IDiskScanService diskScanService, IAniDbTitlesService titles)
        {
            _diskScanService = diskScanService;
            _titles = titles;
        }

        // Turns a library folder name ("[Group] Title (BD 1080p) [anidb-7525]") into a title search term.
        public static string CleanFolderName(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return name;
            }

            var aniDbId = AniDbIdRegex.Match(name);

            if (aniDbId.Success)
            {
                return $"anidb:{aniDbId.Groups["id"].Value}";
            }

            var cleaned = GroupRegex.Replace(name, " ");

            cleaned = QualityRegex.Replace(cleaned, " ");

            // Scene-style "Title.Name.S01" folders use dots/underscores instead of spaces.
            if (!name.Contains(' '))
            {
                cleaned = cleaned.Replace('.', ' ').Replace('_', ' ');
            }

            cleaned = Regex.Replace(cleaned, @"\s+", " ").Trim(' ', '-', '.', '_');

            return cleaned.Length == 0 ? name : cleaned;
        }

        public List<int> ResolveAniDbIds(string folder)
        {
            var perTitle = _diskScanService.GetVideoFiles(folder)
                .Select(f => Parser.Parser.ParseTitle(Path.GetFileNameWithoutExtension(f))?.SeriesTitle)
                .Where(t => !string.IsNullOrWhiteSpace(t))
                .GroupBy(t => t.CleanSeriesTitle())
                .OrderByDescending(g => g.Count());

            var aniDbIds = new List<int>();

            foreach (var group in perTitle)
            {
                var match = _titles.Search(group.First(), 10).FirstOrDefault(t => (t.CleanTitle ?? t.Title.CleanSeriesTitle()) == group.Key);

                if (match != null && !aniDbIds.Contains(match.AniDbId))
                {
                    aniDbIds.Add(match.AniDbId);
                }
            }

            return aniDbIds;
        }
    }
}
