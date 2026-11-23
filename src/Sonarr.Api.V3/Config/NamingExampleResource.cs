using NzbDrone.Core.Organizer;

namespace Sonarr.Api.V3.Config
{
    public class NamingExampleResource
    {
        public string AnimeEpisodeExample { get; set; }
        public string AnimeMultiEpisodeExample { get; set; }
        public string SeriesFolderExample { get; set; }
        public string FranchiseFolderExample { get; set; }
        public string EntryFolderExample { get; set; }
        public string UnmappedFolderExample { get; set; }
        public string MovieExample { get; set; }
        public string SeasonFolderExample { get; set; }
        public string SpecialsFolderExample { get; set; }
    }

    public static class NamingConfigResourceMapper
    {
        public static NamingConfigResource ToResource(this NamingConfig model)
        {
            return new NamingConfigResource
            {
                Id = model.Id,

                RenameEpisodes = model.RenameEpisodes,
                ReplaceIllegalCharacters = model.ReplaceIllegalCharacters,
                ColonReplacementFormat = (int)model.ColonReplacementFormat,
                CustomColonReplacementFormat = model.CustomColonReplacementFormat,
                MultiEpisodeStyle = (int)model.MultiEpisodeStyle,
                StandardEpisodeFormat = model.EpisodeFormat,
                DailyEpisodeFormat = model.EpisodeFormat,
                AnimeEpisodeFormat = model.EpisodeFormat,
                SeriesFolderFormat = model.SeriesFolderFormat,
                FranchiseFolderFormat = model.FranchiseFolderFormat,
                EntryFolderFormat = model.EntryFolderFormat,
                UnmappedFolderFormat = model.UnmappedFolderFormat,
                MovieFormat = model.MovieFormat,
                SeasonFolderFormat = model.SeasonFolderFormat,
                SpecialsFolderFormat = model.SpecialsFolderFormat,
                FolderGrouping = (int)model.FolderGrouping,
                OutputNumbering = (int)model.OutputNumbering,
                MovieRootFolder = model.MovieRootFolder,
                MovieLayout = (int)model.MovieLayout
            };
        }

        public static NamingConfig ToModel(this NamingConfigResource resource)
        {
            return new NamingConfig
            {
                Id = resource.Id,

                RenameEpisodes = resource.RenameEpisodes,
                ReplaceIllegalCharacters = resource.ReplaceIllegalCharacters,
                MultiEpisodeStyle = (MultiEpisodeStyle)resource.MultiEpisodeStyle,
                ColonReplacementFormat = (ColonReplacementFormat)resource.ColonReplacementFormat,
                CustomColonReplacementFormat = resource.CustomColonReplacementFormat ?? "",
                EpisodeFormat = resource.AnimeEpisodeFormat ?? resource.StandardEpisodeFormat,
                SeriesFolderFormat = resource.SeriesFolderFormat,
                FranchiseFolderFormat = resource.FranchiseFolderFormat ?? NamingConfig.Default.FranchiseFolderFormat,
                EntryFolderFormat = resource.EntryFolderFormat ?? NamingConfig.Default.EntryFolderFormat,
                UnmappedFolderFormat = resource.UnmappedFolderFormat ?? NamingConfig.Default.UnmappedFolderFormat,
                MovieFormat = resource.MovieFormat ?? NamingConfig.Default.MovieFormat,
                SeasonFolderFormat = resource.SeasonFolderFormat,
                SpecialsFolderFormat = resource.SpecialsFolderFormat,
                FolderGrouping = (FolderGrouping)resource.FolderGrouping,
                OutputNumbering = (OutputNumbering)resource.OutputNumbering,
                MovieRootFolder = resource.MovieRootFolder ?? "",
                MovieLayout = (MovieLayout)resource.MovieLayout
            };
        }
    }
}
