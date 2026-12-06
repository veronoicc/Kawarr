using FluentValidation;
using Kawarr.Api.V5.Provider;
using Kawarr.Http;
using NzbDrone.Core.ImportLists;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Validation;
using NzbDrone.Core.Validation.Paths;
using NzbDrone.SignalR;

namespace Kawarr.Api.V5.ImportLists;

[V5ApiController]
public class ImportListController : ProviderControllerBase<ImportListResource, ImportListBulkResource, IImportList, ImportListDefinition>
{
    public static readonly ImportListResourceMapper ResourceMapper = new();
    public static readonly ImportListBulkResourceMapper BulkResourceMapper = new();

    public ImportListController(IBroadcastSignalRMessage signalRBroadcaster,
        IImportListFactory importListFactory,
        RootFolderExistsValidator rootFolderExistsValidator,
        QualityProfileExistsValidator qualityProfileExistsValidator)
        : base(signalRBroadcaster, importListFactory, "importlist", ResourceMapper, BulkResourceMapper)
    {
        SharedValidator.RuleFor(c => c.RootFolderPath).Cascade(CascadeMode.Stop)
            .IsValidPath()
            .SetValidator(rootFolderExistsValidator);

        SharedValidator.RuleFor(c => c.QualityProfileId).Cascade(CascadeMode.Stop)
            .ValidId()
            .SetValidator(qualityProfileExistsValidator);

        SharedValidator.RuleFor(c => c.Language).Cascade(CascadeMode.Stop)
            .NotNull()
            .Must(l => IsoLanguages.Get(l!) != null)
            .WithMessage("Invalid Language value");

        SharedValidator.RuleFor(c => c.EpisodesAhead).GreaterThanOrEqualTo(0);
        SharedValidator.RuleFor(c => c.WatchedDeleteGraceDays).GreaterThanOrEqualTo(0);
    }
}
