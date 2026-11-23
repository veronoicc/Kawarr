using NzbDrone.Core.MetadataSource.AniList;

namespace Sonarr.Api.V5.Seasonal;

public class SeasonalResource
{
    public int AniListId { get; set; }
    public int? MalId { get; set; }

    // Null when the mapping data has no AniDB id for this AniList entry (cannot be added).
    public int? AniDbId { get; set; }
    public string? TitleRomaji { get; set; }
    public string? TitleEnglish { get; set; }
    public string? TitleNative { get; set; }
    public string? Format { get; set; }
    public int? Episodes { get; set; }
    public string? Studio { get; set; }
    public DateTime? StartDate { get; set; }
    public DateTime? NextAiringUtc { get; set; }
    public int? NextAiringEpisode { get; set; }
    public string? CoverImage { get; set; }
    public List<string> Genres { get; set; } = [];
    public string? TitleSlug { get; set; }
    public bool InLibrary { get; set; }
    public int? SeriesId { get; set; }
}

public static class SeasonalResourceMapper
{
    public static SeasonalResource ToResource(this AniListMedia media, int? aniDbId)
    {
        var start = media.StartDate;

        return new SeasonalResource
        {
            AniListId = media.Id,
            MalId = media.IdMal,
            AniDbId = aniDbId,
            TitleRomaji = media.Title?.Romaji,
            TitleEnglish = media.Title?.English,
            TitleNative = media.Title?.Native,
            Format = media.Format,
            Episodes = media.Episodes,
            Studio = media.Studios?.Nodes.FirstOrDefault()?.Name,
            StartDate = start?.Year != null ? new DateTime(start.Year.Value, start.Month ?? 1, start.Day ?? 1, 0, 0, 0, DateTimeKind.Utc) : null,
            NextAiringUtc = media.NextAiringEpisode != null ? DateTimeOffset.FromUnixTimeSeconds(media.NextAiringEpisode.AiringAt).UtcDateTime : null,
            NextAiringEpisode = media.NextAiringEpisode?.Episode,
            CoverImage = media.CoverImage?.Large,
            Genres = media.Genres
        };
    }
}
