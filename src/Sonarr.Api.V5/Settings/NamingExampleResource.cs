using NzbDrone.Core.Organizer;

namespace Sonarr.Api.V5.Settings;

public class NamingExampleResource
{
    public string? AnimeEpisodeExample { get; set; }
    public string? AnimeMultiEpisodeExample { get; set; }
    public string? AnimeSpecialExample { get; set; }
    public string? SeriesFolderExample { get; set; }
    public string? FranchiseFolderExample { get; set; }
    public string? EntryFolderExample { get; set; }
    public string? UnmappedFolderExample { get; set; }
    public string? MovieExample { get; set; }
    public string? SeasonFolderExample { get; set; }
    public string? SpecialsFolderExample { get; set; }
}

public static class NamingConfigResourceMapper
{
    public static NamingSettingsResource ToResource(this NamingConfig model)
    {
        return new NamingSettingsResource
        {
            Id = model.Id,

            RenameEpisodes = model.RenameEpisodes,
            ReplaceIllegalCharacters = model.ReplaceIllegalCharacters,
            ColonReplacementFormat = (int)model.ColonReplacementFormat,
            CustomColonReplacementFormat = model.CustomColonReplacementFormat,
            MultiEpisodeStyle = (int)model.MultiEpisodeStyle,
            EpisodeFormat = model.EpisodeFormat,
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

    public static NamingConfig ToModel(this NamingSettingsResource resource)
    {
        return new NamingConfig
        {
            Id = resource.Id,

            RenameEpisodes = resource.RenameEpisodes,
            ReplaceIllegalCharacters = resource.ReplaceIllegalCharacters,
            MultiEpisodeStyle = (MultiEpisodeStyle)resource.MultiEpisodeStyle,
            ColonReplacementFormat = (ColonReplacementFormat)resource.ColonReplacementFormat,
            CustomColonReplacementFormat = resource.CustomColonReplacementFormat ?? "",
            EpisodeFormat = resource.EpisodeFormat,
            SeriesFolderFormat = resource.SeriesFolderFormat,
            FranchiseFolderFormat = resource.FranchiseFolderFormat,
            EntryFolderFormat = resource.EntryFolderFormat,
            UnmappedFolderFormat = resource.UnmappedFolderFormat,
            MovieFormat = resource.MovieFormat,
            SeasonFolderFormat = resource.SeasonFolderFormat,
            SpecialsFolderFormat = resource.SpecialsFolderFormat,
            FolderGrouping = (FolderGrouping)resource.FolderGrouping,
            OutputNumbering = (OutputNumbering)resource.OutputNumbering,
            MovieRootFolder = resource.MovieRootFolder ?? "",
            MovieLayout = (MovieLayout)resource.MovieLayout
        };
    }
}
