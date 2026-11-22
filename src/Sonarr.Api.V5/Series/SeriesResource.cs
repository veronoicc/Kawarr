using System.Text.Json.Serialization;
using NzbDrone.Core.Languages;
using NzbDrone.Core.MediaCover;
using NzbDrone.Core.Tv;
using Sonarr.Http.REST;
using Swashbuckle.AspNetCore.Annotations;

namespace Sonarr.Api.V5.Series;

public class SeriesResource : RestResource
{
    public string? Title { get; set; }
    public List<AlternateTitleResource>? AlternateTitles { get; set; }
    public string? SortTitle { get; set; }
    public SeriesStatusType Status { get; set; }
    public bool Ended => Status == SeriesStatusType.Ended;
    public string? ProfileName { get; set; }
    public string? Overview { get; set; }
    public DateTime? NextAiring { get; set; }
    public DateTime? PreviousAiring { get; set; }
    public List<MediaCover>? Images { get; set; }
    public Language? Language { get; set; }
    public Language? OriginalLanguage { get; set; }
    public string? RemotePoster { get; set; }
    public List<SeasonResource> Seasons { get; set; } = [];
    public List<SeriesTranslationResource> Translations { get; set; } = [];
    public int Year { get; set; }
    public string? Path { get; set; }
    public string? PendingPath { get; set; }
    public int QualityProfileId { get; set; }
    public bool SeasonFolder { get; set; }
    public bool Monitored { get; set; }
    public NewItemMonitorTypes MonitorNewItems { get; set; }
    public int Runtime { get; set; }
    public int TvdbId { get; set; }
    public int TmdbId { get; set; }
    public HashSet<int>? MalIds { get; set; }
    public HashSet<int>? AniListIds { get; set; }
    public DateTime? FirstAired { get; set; }
    public DateTime? LastAired { get; set; }
    public string? OriginalTitle { get; set; }
    public string? CleanTitle { get; set; }
    public string? CleanOriginalTitle { get; set; }
    public string? ImdbId { get; set; }
    public string? TitleSlug { get; set; }
    public string? RootFolderPath { get; set; }
    public string? Folder { get; set; }
    public List<SeriesFolderResource> Folders { get; set; } = [];
    public List<string>? Genres { get; set; }
    public HashSet<int>? Tags { get; set; }
    public DateTime Added { get; set; }
    public AddSeriesOptions? AddOptions { get; set; }
    public Ratings? Ratings { get; set; }
    public SeriesStatisticsResource? Statistics { get; set; }
    public bool? EpisodesChanged { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    [SwaggerIgnore]
    public bool? IsExcluded { get; set; }
    public int AniDbId { get; set; }
    public int FranchiseId { get; set; }
    public AnimeFormat Format { get; set; }
    public string? TitleRomaji { get; set; }
    public string? TitleEnglish { get; set; }
    public string? TitleNative { get; set; }
    public string? MainTitleOverride { get; set; }
    public AnimeSeason AnimeSeason { get; set; }
    public int? SeasonYear { get; set; }
    public DayOfWeek? BroadcastDay { get; set; }
    public string? BroadcastTimeJst { get; set; }
    public List<string>? Studios { get; set; }
    public string? SourceMaterial { get; set; }
    public bool IsAdult { get; set; }
    public int AbsoluteOffset { get; set; }
    public int? AbsoluteOffsetOverride { get; set; }
    public int EpisodeCount { get; set; }
    public AudioPreference AudioPreference { get; set; }
    public bool SkipFiller { get; set; }
    public bool SkipRecap { get; set; }
    public string? AnimeScheduleRoute { get; set; }
    public bool GroupStalled { get; set; }
}

public static class SeriesResourceMapper
{
    public static SeriesResource ToResource(this NzbDrone.Core.Tv.Series model, bool includeSeasonImages = false)
    {
        return new SeriesResource
        {
            Id = model.Id,
            Title = model.Title,
            SortTitle = model.SortTitle,
            AlternateTitles = model.Titles?.Select(t => new AlternateTitleResource { Title = t.Title, Language = t.Language, Type = t.Type }).ToList(),
            Status = model.Status,
            Overview = model.Overview,
            Images = model.Images?.Select(i => new MediaCover(i.CoverType, i.RemoteUrl) { Url = i.Url }).ToList(),
            Language = model.Language ?? Language.English,
            Seasons = model.Seasons.ToResource(includeSeasonImages),
            Translations = model.Translations.ToResource(),
            Year = model.Year,
            OriginalLanguage = model.OriginalLanguage,
            Path = model.Path,
            PendingPath = model.PendingPath,
            QualityProfileId = model.QualityProfileId,
            SeasonFolder = model.SeasonFolder,
            Monitored = model.Monitored,
            MonitorNewItems = model.MonitorNewItems,
            Runtime = model.Runtime,
            TvdbId = model.TvdbId,
            TmdbId = model.TmdbId,
            MalIds = model.MalIds,
            AniListIds = model.AniListIds,
            FirstAired = model.FirstAired,
            LastAired = model.LastAired,
            OriginalTitle = model.OriginalTitle,
            CleanTitle = model.CleanTitle,
            CleanOriginalTitle = model.CleanOriginalTitle,
            ImdbId = model.ImdbId,
            TitleSlug = model.TitleSlug,
            Genres = model.Genres,
            Tags = model.Tags,
            Added = model.Added,
            AddOptions = model.AddOptions,
            Ratings = model.Ratings ?? new Ratings(),
            AniDbId = model.AniDbId,
            FranchiseId = model.FranchiseId,
            Format = model.Format,
            TitleRomaji = model.TitleRomaji,
            TitleEnglish = model.TitleEnglish,
            TitleNative = model.TitleNative,
            MainTitleOverride = model.MainTitleOverride,
            AnimeSeason = model.AnimeSeason,
            SeasonYear = model.SeasonYear,
            BroadcastDay = model.BroadcastDay,
            BroadcastTimeJst = model.BroadcastTimeJst,
            Studios = model.Studios,
            SourceMaterial = model.SourceMaterial,
            IsAdult = model.IsAdult,
            AbsoluteOffset = model.AbsoluteOffset,
            AbsoluteOffsetOverride = model.AbsoluteOffsetOverride,
            EpisodeCount = model.EpisodeCount,
            AudioPreference = model.AudioPreference,
            SkipFiller = model.SkipFiller,
            SkipRecap = model.SkipRecap,
            AnimeScheduleRoute = model.AnimeScheduleRoute,
            GroupStalled = model.GroupStalled
        };
    }

    public static NzbDrone.Core.Tv.Series ToModel(this SeriesResource resource)
    {
        return new NzbDrone.Core.Tv.Series
        {
            Id = resource.Id,
            Title = resource.Title,
            SortTitle = resource.SortTitle,
            Status = resource.Status,
            Overview = resource.Overview,
            Images = resource.Images,
            Language = resource.Language ?? Language.English,
            Seasons = resource.Seasons?.ToModel() ?? [],
            Year = resource.Year,
            OriginalLanguage = resource.OriginalLanguage,
            Path = resource.Path,
            QualityProfileId = resource.QualityProfileId,
            SeasonFolder = resource.SeasonFolder,
            Monitored = resource.Monitored,
            MonitorNewItems = resource.MonitorNewItems,
            Runtime = resource.Runtime,
            TvdbId = resource.TvdbId,
            TmdbId = resource.TmdbId,
            MalIds = resource.MalIds,
            AniListIds = resource.AniListIds,
            FirstAired = resource.FirstAired,
            OriginalTitle = resource.OriginalTitle,
            CleanTitle = resource.CleanTitle,
            CleanOriginalTitle = resource.CleanOriginalTitle,
            ImdbId = resource.ImdbId,
            TitleSlug = resource.TitleSlug,
            RootFolderPath = resource.RootFolderPath,
            Genres = resource.Genres,
            Tags = resource.Tags,
            Added = resource.Added,
            AddOptions = resource.AddOptions,
            Ratings = resource.Ratings,
            AniDbId = resource.AniDbId,
            MainTitleOverride = resource.MainTitleOverride,
            AbsoluteOffsetOverride = resource.AbsoluteOffsetOverride,
            AudioPreference = resource.AudioPreference,
            SkipFiller = resource.SkipFiller,
            SkipRecap = resource.SkipRecap
        };
    }

    public static NzbDrone.Core.Tv.Series ToModel(this SeriesResource resource, NzbDrone.Core.Tv.Series series)
    {
        var updatedSeries = resource.ToModel();

        series.ApplyChanges(updatedSeries);

        return series;
    }

    public static List<SeriesResource> ToResource(this IEnumerable<NzbDrone.Core.Tv.Series> series,
        bool includeSeasonImages = false)
    {
        return series.Select(s => ToResource(s, includeSeasonImages)).ToList();
    }

    public static List<NzbDrone.Core.Tv.Series> ToModel(this IEnumerable<SeriesResource> resources)
    {
        return resources.Select(ToModel).ToList();
    }
}
