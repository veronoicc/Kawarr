using FluentValidation;
using FluentValidation.Results;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Organizer;
using Sonarr.Http;
using Sonarr.Http.REST;
using Sonarr.Http.REST.Attributes;

namespace Sonarr.Api.V5.Settings;

[V5ApiController("settings/naming")]
public class NamingSettingsController : RestController<NamingSettingsResource>
{
    private readonly INamingConfigService _namingConfigService;
    private readonly IFilenameSampleService _filenameSampleService;
    private readonly IFilenameValidationService _filenameValidationService;

    public NamingSettingsController(INamingConfigService namingConfigService,
                              IFilenameSampleService filenameSampleService,
                              IFilenameValidationService filenameValidationService)
    {
        _namingConfigService = namingConfigService;
        _filenameSampleService = filenameSampleService;
        _filenameValidationService = filenameValidationService;

        SharedValidator.RuleFor(c => c.MultiEpisodeStyle).InclusiveBetween(0, 5);
        SharedValidator.RuleFor(c => c.EpisodeFormat).ValidEpisodeFormat();
        SharedValidator.RuleFor(c => c.SeriesFolderFormat).ValidSeriesFolderFormat();
        SharedValidator.RuleFor(c => c.FranchiseFolderFormat).ValidFranchiseFolderFormat();
        SharedValidator.RuleFor(c => c.EntryFolderFormat).ValidAnimeFolderFormat();
        SharedValidator.RuleFor(c => c.UnmappedFolderFormat).ValidAnimeFolderFormat();
        SharedValidator.RuleFor(c => c.MovieFormat).ValidAnimeFolderFormat();
        SharedValidator.RuleFor(c => c.SeasonFolderFormat).ValidSeasonFolderFormat();
        SharedValidator.RuleFor(c => c.SpecialsFolderFormat).ValidSpecialsFolderFormat();
        SharedValidator.RuleFor(c => c.FolderGrouping).InclusiveBetween(0, 1);
        SharedValidator.RuleFor(c => c.OutputNumbering).InclusiveBetween(0, 2);
        SharedValidator.RuleFor(c => c.MovieLayout).InclusiveBetween(0, 1);
        SharedValidator.RuleFor(c => c.CustomColonReplacementFormat).ValidCustomColonReplacement().When(c => c.ColonReplacementFormat == (int)ColonReplacementFormat.Custom);
    }

    protected override NamingSettingsResource GetResourceById(int id)
    {
        return _namingConfigService.GetConfig().ToResource();
    }

    [HttpGet]
    [Produces("application/json")]
    public Ok<NamingSettingsResource> GetNamingConfig()
    {
        return TypedResults.Ok(GetResourceById(1));
    }

    [RestPutById]
    [Consumes("application/json")]
    public Results<Accepted<NamingSettingsResource>, NotFound> UpdateNamingConfig([FromBody] NamingSettingsResource resource)
    {
        var nameSpec = resource.ToModel();
        ValidateFormatResult(nameSpec);

        _namingConfigService.Save(nameSpec);

        return TypedAccepted(resource.Id);
    }

    [HttpGet("examples")]
    [Produces("application/json")]
    public Ok<NamingExampleResource> GetExamples([FromQuery] NamingSettingsResource settings)
    {
        if (settings.Id == 0)
        {
            settings = GetResourceById(1);
        }

        var nameSpec = settings.ToModel();
        var sampleResource = new NamingExampleResource();

        var animeEpisodeSampleResult = _filenameSampleService.GetAnimeSample(nameSpec);
        var animeMultiEpisodeSampleResult = _filenameSampleService.GetAnimeMultiEpisodeSample(nameSpec);

        sampleResource.AnimeEpisodeExample = _filenameValidationService.ValidateAnimeFilename(animeEpisodeSampleResult) != null
                ? null
                : animeEpisodeSampleResult.FileName;

        sampleResource.AnimeMultiEpisodeExample = _filenameValidationService.ValidateAnimeFilename(animeMultiEpisodeSampleResult) != null
                ? null
                : animeMultiEpisodeSampleResult.FileName;

        var animeSpecialSampleResult = _filenameSampleService.GetAnimeSpecialSample(nameSpec);

        sampleResource.AnimeSpecialExample = animeSpecialSampleResult.FileName.IsNullOrWhiteSpace() ? null : animeSpecialSampleResult.FileName;

        sampleResource.SeriesFolderExample = nameSpec.SeriesFolderFormat.IsNullOrWhiteSpace()
            ? null
            : _filenameSampleService.GetSeriesFolderSample(nameSpec);

        sampleResource.FranchiseFolderExample = nameSpec.FranchiseFolderFormat.IsNullOrWhiteSpace()
            ? null
            : _filenameSampleService.GetFranchiseFolderSample(nameSpec);

        sampleResource.EntryFolderExample = nameSpec.EntryFolderFormat.IsNullOrWhiteSpace()
            ? null
            : _filenameSampleService.GetEntryFolderSample(nameSpec);

        sampleResource.UnmappedFolderExample = nameSpec.UnmappedFolderFormat.IsNullOrWhiteSpace()
            ? null
            : _filenameSampleService.GetUnmappedFolderSample(nameSpec);

        sampleResource.MovieExample = nameSpec.MovieFormat.IsNullOrWhiteSpace()
            ? null
            : _filenameSampleService.GetMovieSample(nameSpec);

        sampleResource.SeasonFolderExample = nameSpec.SeasonFolderFormat.IsNullOrWhiteSpace()
            ? null
            : _filenameSampleService.GetSeasonFolderSample(nameSpec);

        sampleResource.SpecialsFolderExample = nameSpec.SpecialsFolderFormat.IsNullOrWhiteSpace()
            ? null
            : _filenameSampleService.GetSpecialsFolderSample(nameSpec);

        return TypedResults.Ok(sampleResource);
    }

    private void ValidateFormatResult(NamingConfig nameSpec)
    {
        var animeEpisodeSampleResult = _filenameSampleService.GetAnimeSample(nameSpec);
        var animeMultiEpisodeSampleResult = _filenameSampleService.GetAnimeMultiEpisodeSample(nameSpec);

        var animeEpisodeValidationResult = _filenameValidationService.ValidateAnimeFilename(animeEpisodeSampleResult);
        var animeMultiEpisodeValidationResult = _filenameValidationService.ValidateAnimeFilename(animeMultiEpisodeSampleResult);

        var validationFailures = new List<ValidationFailure>();

        validationFailures.AddIfNotNull(animeEpisodeValidationResult);
        validationFailures.AddIfNotNull(animeMultiEpisodeValidationResult);

        if (validationFailures.Any())
        {
            throw new ValidationException(validationFailures.DistinctBy(v => v.PropertyName).ToArray());
        }
    }
}
