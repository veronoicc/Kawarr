using System.Collections.Generic;
using NzbDrone.Core.Localization;
using NzbDrone.Core.MetadataSource;
using NzbDrone.Core.MetadataSource.Jikan;

namespace NzbDrone.Core.HealthCheck.Checks
{
    [CheckOn(typeof(ReferenceDataUpdatedEvent))]
    public class FillerDataUnavailableCheck : HealthCheckBase
    {
        private readonly IFillerService _fillerService;

        public FillerDataUnavailableCheck(IFillerService fillerService, ILocalizationService localizationService)
            : base(localizationService)
        {
            _fillerService = fillerService;
        }

        public override HealthCheck Check()
        {
            var error = _fillerService.LastUpdateError;

            if (error == null)
            {
                return new HealthCheck(GetType());
            }

            return new HealthCheck(GetType(),
                HealthCheckResult.Warning,
                HealthCheckReason.FillerDataUnavailable,
                _localizationService.GetLocalizedString("FillerDataUnavailableHealthCheckMessage", new Dictionary<string, object> { { "reason", error } }));
        }
    }
}
