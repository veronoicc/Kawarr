using System.Collections.Generic;
using NzbDrone.Core.Community;
using NzbDrone.Core.Localization;

namespace NzbDrone.Core.HealthCheck.Checks
{
    [CheckOn(typeof(CommunityDataUpdatedEvent))]
    public class CommunityDataCheck : HealthCheckBase
    {
        private readonly ICommunityDataService _communityDataService;

        public CommunityDataCheck(ICommunityDataService communityDataService, ILocalizationService localizationService)
            : base(localizationService)
        {
            _communityDataService = communityDataService;
        }

        public override HealthCheck Check()
        {
            var error = _communityDataService.LastUpdateError;

            if (error == null)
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
