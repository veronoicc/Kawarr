using NzbDrone.Core.Datastore;

namespace NzbDrone.Core.Organizer
{
    public class NamingConfig : ModelBase
    {
        public const string DefaultEpisodeFormat = "{Franchise Title} - S{Output Season:00}E{Output Episode:00} - {Episode Title} {[Quality Full]}{[Audio Info]}{[Release Group]}";

        public static NamingConfig Default => new NamingConfig
        {
            RenameEpisodes = false,
            ReplaceIllegalCharacters = true,
            ColonReplacementFormat = ColonReplacementFormat.Smart,
            CustomColonReplacementFormat = string.Empty,
            MultiEpisodeStyle = MultiEpisodeStyle.PrefixedRange,
            EpisodeFormat = DefaultEpisodeFormat,
            SeriesFolderFormat = "{Series Title}",
            FranchiseFolderFormat = "{Franchise Title}",
            EntryFolderFormat = "{Entry Title} [anidb-{AniDB Id}]",
            UnmappedFolderFormat = "{Entry Title}",
            MovieFormat = "{Entry Title} ({Year})",
            SeasonFolderFormat = "Season {Output Season:00}",
            SpecialsFolderFormat = "Specials",
            FolderGrouping = FolderGrouping.Franchise,
            OutputNumbering = OutputNumbering.Tmdb,
            MovieRootFolder = string.Empty,
            MovieLayout = MovieLayout.InFranchise
        };

        public bool RenameEpisodes { get; set; }
        public bool ReplaceIllegalCharacters { get; set; }
        public ColonReplacementFormat ColonReplacementFormat { get; set; }
        public string CustomColonReplacementFormat { get; set; }
        public MultiEpisodeStyle MultiEpisodeStyle { get; set; }
        public string EpisodeFormat { get; set; }
        public string SeriesFolderFormat { get; set; }
        public string FranchiseFolderFormat { get; set; }
        public string EntryFolderFormat { get; set; }
        public string UnmappedFolderFormat { get; set; }
        public string MovieFormat { get; set; }
        public string SeasonFolderFormat { get; set; }
        public string SpecialsFolderFormat { get; set; }
        public FolderGrouping FolderGrouping { get; set; }
        public OutputNumbering OutputNumbering { get; set; }
        public string MovieRootFolder { get; set; }
        public MovieLayout MovieLayout { get; set; }
    }

    public enum FolderGrouping
    {
        Franchise = 0,
        Entry = 1
    }

    public enum OutputNumbering
    {
        Tmdb = 0,
        Tvdb = 1,
        AniDb = 2
    }

    public enum MovieLayout
    {
        InFranchise = 0,
        SeparateMovieFolder = 1
    }
}
