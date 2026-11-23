using Kawarr.Http.REST;
using NzbDrone.Core.Configuration;

namespace Kawarr.Api.V5.Config;

public class MetadataSourceConfigResource : RestResource
{
    public TitleLanguage TitleLanguage { get; set; }
    public string? AniDbUsername { get; set; }
    public string? AniDbPassword { get; set; }
    public int AniDbUdpPort { get; set; }
    public string? AniListClientId { get; set; }
    public string? MalClientId { get; set; }
    public string? TmdbApiKey { get; set; }
    public string? AnimeScheduleToken { get; set; }
    public string? CommunityDataUrl { get; set; }
    public int StreamingDelayMinutes { get; set; }
    public int GroupFallbackHours { get; set; }
}

public static class MetadataSourceConfigResourceMapper
{
    // Secrets are never echoed back: a set value is returned as this literal and ignored again on PUT.
    public const string SecretMask = "********";

    public static MetadataSourceConfigResource ToResource(IConfigService model)
    {
        return new MetadataSourceConfigResource
        {
            TitleLanguage = model.TitleLanguage,
            AniDbUsername = model.AniDbUsername,
            AniDbPassword = Mask(model.AniDbPassword),
            AniDbUdpPort = model.AniDbUdpPort,
            AniListClientId = model.AniListClientId,
            MalClientId = model.MalClientId,
            TmdbApiKey = Mask(model.TmdbApiKey),
            AnimeScheduleToken = Mask(model.AnimeScheduleToken),
            CommunityDataUrl = model.CommunityDataUrl,
            StreamingDelayMinutes = model.StreamingDelayMinutes,
            GroupFallbackHours = model.GroupFallbackHours
        };
    }

    public static string Unmask(string? submitted, string stored)
    {
        return submitted == SecretMask ? stored : submitted ?? string.Empty;
    }

    private static string Mask(string value)
    {
        return string.IsNullOrEmpty(value) ? string.Empty : SecretMask;
    }
}
