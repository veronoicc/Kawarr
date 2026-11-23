using Sonarr.Http.REST;

namespace Sonarr.Api.V3.Config
{
    public class NamingConfigResource : RestResource
    {
        public bool RenameEpisodes { get; set; }
        public bool ReplaceIllegalCharacters { get; set; }
        public int ColonReplacementFormat { get; set; }
        public string CustomColonReplacementFormat { get; set; }
        public int MultiEpisodeStyle { get; set; }

        // Legacy v3 shape: all three carry the single Kawarr episode format; on write AnimeEpisodeFormat wins.
        public string StandardEpisodeFormat { get; set; }
        public string DailyEpisodeFormat { get; set; }
        public string AnimeEpisodeFormat { get; set; }
        public string SeriesFolderFormat { get; set; }
        public string FranchiseFolderFormat { get; set; }
        public string EntryFolderFormat { get; set; }
        public string UnmappedFolderFormat { get; set; }
        public string MovieFormat { get; set; }
        public string SeasonFolderFormat { get; set; }
        public string SpecialsFolderFormat { get; set; }
        public int FolderGrouping { get; set; }
        public int OutputNumbering { get; set; }
        public string MovieRootFolder { get; set; }
        public int MovieLayout { get; set; }
    }
}
