using System.Collections.Generic;
using NzbDrone.Core.Localization;
using NzbDrone.Core.MetadataSource;
using NzbDrone.Core.MetadataSource.Mappings;

namespace NzbDrone.Core.HealthCheck.Checks
{
    [CheckOn(typeof(ReferenceDataUpdatedEvent))]
    public class AnimeMappingsOutdatedCheck : HealthCheckBase
    {
        private readonly IAnimeMappingService _mappingService;

        public AnimeMappingsOutdatedCheck(IAnimeMappingService mappingService, ILocalizationService localizationService)
            : base(localizationService)
        {
            _mappingService = mappingService;
        }

        public override HealthCheck Check()
        {
            var error = _mappingService.LastUpdateError;

            if (error == null)
            {
                return new HealthCheck(GetType());
            }

            return new HealthCheck(GetType(),
                HealthCheckResult.Warning,
                HealthCheckReason.AnimeMappingsOutdated,
                _localizationService.GetLocalizedString("AnimeMappingsOutdatedHealthCheckMessage", new Dictionary<string, object> { { "reason", error } }));
        }
    }
}
