using System.Collections.Generic;
using NzbDrone.Core.Community;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.Configuration.Events;
using NzbDrone.Core.Localization;

namespace NzbDrone.Core.HealthCheck.Checks
{
    [CheckOn(typeof(CommunityDataUpdatedEvent))]
    [CheckOn(typeof(ConfigSavedEvent))]
    public class CommunityDataCheck : HealthCheckBase
    {
        private readonly ICommunityDataService _communityDataService;
        private readonly IConfigService _configService;

        public CommunityDataCheck(ICommunityDataService communityDataService, IConfigService configService, ILocalizationService localizationService)
            : base(localizationService)
        {
            _communityDataService = communityDataService;
            _configService = configService;
        }

        public override HealthCheck Check()
        {
            var error = _communityDataService.LastUpdateError;

            if (error == null || string.IsNullOrWhiteSpace(_configService.CommunityDataUrl))
            {
                return new HealthCheck(GetType());
            }

            return new HealthCheck(GetType(),
                HealthCheckResult.Warning,
                HealthCheckReason.CommunityDataOutdated,
                _localizationService.GetLocalizedString("CommunityDataHealthCheckMessage", new Dictionary<string, object> { { "reason", error } }));
        }
    }
}
