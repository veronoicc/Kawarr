using System.Collections.Generic;
using NzbDrone.Core.Localization;
using NzbDrone.Core.MetadataSource;
using NzbDrone.Core.MetadataSource.AniDb;

namespace NzbDrone.Core.HealthCheck.Checks
{
    [CheckOn(typeof(ReferenceDataUpdatedEvent))]
    public class AniDbTitlesOutdatedCheck : HealthCheckBase
    {
        private readonly IAniDbTitlesService _titlesService;

        public AniDbTitlesOutdatedCheck(IAniDbTitlesService titlesService, ILocalizationService localizationService)
            : base(localizationService)
        {
            _titlesService = titlesService;
        }

        public override HealthCheck Check()
        {
            var error = _titlesService.LastUpdateError;

            if (error == null)
            {
                return new HealthCheck(GetType());
            }

            return new HealthCheck(GetType(),
                HealthCheckResult.Warning,
                HealthCheckReason.AniDbTitlesOutdated,
                _localizationService.GetLocalizedString("AniDbTitlesOutdatedHealthCheckMessage", new Dictionary<string, object> { { "reason", error } }));
        }
    }
}
