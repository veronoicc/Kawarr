using FluentValidation;
using Kawarr.Api.V5.Settings;
using Kawarr.Http;
using Kawarr.Http.REST.Attributes;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using NzbDrone.Core.Configuration;

namespace Kawarr.Api.V5.Config;

[V5ApiController("config/metadatasource")]
public class MetadataSourceConfigController : SettingsController<MetadataSourceConfigResource>
{
    private readonly IConfigService _configService;

    public MetadataSourceConfigController(IConfigFileProvider configFileProvider, IConfigService configService)
        : base(configFileProvider, configService)
    {
        _configService = configService;

        SharedValidator.RuleFor(c => c.AniDbUdpPort).InclusiveBetween(1, 65535);
        SharedValidator.RuleFor(c => c.StreamingDelayMinutes).GreaterThanOrEqualTo(0);
        SharedValidator.RuleFor(c => c.GroupFallbackHours).GreaterThanOrEqualTo(0);
        SharedValidator.RuleFor(c => c.CommunityDataUrl)
                       .Must(url => Uri.TryCreate(url, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
                       .When(c => !string.IsNullOrEmpty(c.CommunityDataUrl))
                       .WithMessage("Community data URL must be an http(s) URL or empty");
    }

    [RestPutById]
    [Consumes("application/json")]
    [Produces("application/json")]
    public override Results<Accepted<MetadataSourceConfigResource>, NotFound> SaveSettings([FromBody] MetadataSourceConfigResource resource)
    {
        resource.AniDbPassword = MetadataSourceConfigResourceMapper.Unmask(resource.AniDbPassword, _configService.AniDbPassword);
        resource.TmdbApiKey = MetadataSourceConfigResourceMapper.Unmask(resource.TmdbApiKey, _configService.TmdbApiKey);
        resource.AnimeScheduleToken = MetadataSourceConfigResourceMapper.Unmask(resource.AnimeScheduleToken, _configService.AnimeScheduleToken);

        return base.SaveSettings(resource);
    }

    protected override MetadataSourceConfigResource ToResource(IConfigFileProvider configFile, IConfigService model)
    {
        return MetadataSourceConfigResourceMapper.ToResource(model);
    }
}
