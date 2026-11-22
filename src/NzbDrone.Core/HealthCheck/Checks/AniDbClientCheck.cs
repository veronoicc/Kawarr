using NzbDrone.Core.Localization;
using NzbDrone.Core.MetadataSource;
using NzbDrone.Core.MetadataSource.AniDb;

namespace NzbDrone.Core.HealthCheck.Checks
{
    [CheckOn(typeof(ReferenceDataUpdatedEvent))]
    public class AniDbClientCheck : HealthCheckBase
    {
        private readonly IAniDbHttpClient _aniDbClient;

        public AniDbClientCheck(IAniDbHttpClient aniDbClient, ILocalizationService localizationService)
            : base(localizationService)
        {
            _aniDbClient = aniDbClient;
        }

        public override HealthCheck Check()
        {
            if (!_aniDbClient.ClientRejected)
            {
                return new HealthCheck(GetType());
            }

            return new HealthCheck(GetType(),
                HealthCheckResult.Error,
                HealthCheckReason.AniDbClientRejected,
                _localizationService.GetLocalizedString("AniDbClientHealthCheckMessage"));
        }
    }
}
