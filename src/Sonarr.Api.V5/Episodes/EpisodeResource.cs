using System.Text.Json.Serialization;
using NzbDrone.Core.MediaCover;
using NzbDrone.Core.Tv;
using Sonarr.Api.V5.EpisodeFiles;
using Sonarr.Api.V5.Series;
using Sonarr.Http.REST;
using Swashbuckle.AspNetCore.Annotations;

namespace Sonarr.Api.V5.Episodes
{
    public class EpisodeResource : RestResource
    {
        public int SeriesId { get; set; }
        public int EpisodeFileId { get; set; }
        public int SeasonNumber { get; set; }
        public int EpisodeNumber { get; set; }
        public string? Title { get; set; }
        public string? AirDate { get; set; }
        public DateTime? AirDateUtc { get; set; }
        public DateTime? LastSearchTime { get; set; }
        public int Runtime { get; set; }
        public string? FinaleType { get; set; }
        public string? Overview { get; set; }
        public EpisodeFileResource? EpisodeFile { get; set; }
        public bool HasFile { get; set; }
        public bool Monitored { get; set; }
        public int? AbsoluteEpisodeNumber { get; set; }
        public int AniDbEpisodeId { get; set; }
        public AniDbEpisodeType EpisodeType { get; set; }
        public string? AniDbEpisodeNumber { get; set; }
        public decimal? FractionalNumber { get; set; }
        public int? TvdbSeasonNumber { get; set; }
        public int? TvdbEpisodeNumber { get; set; }
        public int? TmdbSeasonNumber { get; set; }
        public int? TmdbEpisodeNumber { get; set; }
        public string? TitleRomaji { get; set; }
        public string? TitleEnglish { get; set; }
        public string? TitleNative { get; set; }
        public bool IsFiller { get; set; }
        public bool IsRecap { get; set; }
        public DateTime? StreamAirDateUtc { get; set; }
        public DateTime? DubAirDateUtc { get; set; }
        public DateTime? DelayedUntilUtc { get; set; }
        public DateTime? AvailableAtUtc { get; set; }
        public int? AiredAfterSeasonNumber { get; set; }
        public int? AiredBeforeSeasonNumber { get; set; }
        public int? AiredBeforeEpisodeNumber { get; set; }
        public DateTime? EndTime { get; set; }
        public DateTime? GrabDate { get; set; }
        public SeriesResource? Series { get; set; }
        public List<MediaCover>? Images { get; set; }

        // Names of the route watch orders that contain this episode while the franchise's default order does not
        public List<string>? AlternateRoutes { get; set; }

        // Hiding this so people don't think its usable (only used to set the initial state)
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        [SwaggerIgnore]
        public bool Grabbed { get; set; }
    }

    public static class EpisodeResourceMapper
    {
        public static EpisodeResource ToResource(this Episode model)
        {
            return new EpisodeResource
            {
                Id = model.Id,

                SeriesId = model.SeriesId,
                EpisodeFileId = model.EpisodeFileId,
                SeasonNumber = model.SeasonNumber,
                EpisodeNumber = model.EpisodeNumber,
                Title = model.Title,
                AirDate = model.AirDate,
                AirDateUtc = model.AirDateUtc,
                Runtime = model.Runtime,
                FinaleType = model.FinaleType,
                Overview = model.Overview,
                LastSearchTime = model.LastSearchTime,

                // EpisodeFile

                HasFile = model.HasFile,
                Monitored = model.Monitored,
                AbsoluteEpisodeNumber = model.AbsoluteEpisodeNumber,
                AniDbEpisodeId = model.AniDbEpisodeId,
                EpisodeType = model.EpisodeType,
                AniDbEpisodeNumber = model.AniDbEpisodeNumber,
                FractionalNumber = model.FractionalNumber,
                TvdbSeasonNumber = model.TvdbSeasonNumber,
                TvdbEpisodeNumber = model.TvdbEpisodeNumber,
                TmdbSeasonNumber = model.TmdbSeasonNumber,
                TmdbEpisodeNumber = model.TmdbEpisodeNumber,
                TitleRomaji = model.TitleRomaji,
                TitleEnglish = model.TitleEnglish,
                TitleNative = model.TitleNative,
                IsFiller = model.IsFiller,
                IsRecap = model.IsRecap,
                StreamAirDateUtc = model.StreamAirDateUtc,
                DubAirDateUtc = model.DubAirDateUtc,
                DelayedUntilUtc = model.DelayedUntilUtc,
                AvailableAtUtc = model.AvailableAtUtc,
                AiredAfterSeasonNumber = model.AiredAfterSeasonNumber,
                AiredBeforeSeasonNumber = model.AiredBeforeSeasonNumber,
                AiredBeforeEpisodeNumber = model.AiredBeforeEpisodeNumber,

                // Series = model.Series.MapToResource(),
            };
        }

        public static List<EpisodeResource> ToResource(this IEnumerable<Episode> models)
        {
            return models.Select(ToResource).ToList();
        }
    }
}
