using System;
using System.Collections.Generic;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.Localization;
using NzbDrone.Core.MetadataSource;

namespace NzbDrone.Core.HealthCheck.Checks
{
    [CheckOn(typeof(ReferenceDataUpdatedEvent))]
    public class AniDbBannedCheck : HealthCheckBase
    {
        private readonly IConfigService _configService;

        public AniDbBannedCheck(IConfigService configService, ILocalizationService localizationService)
            : base(localizationService)
        {
            _configService = configService;
        }

        public override HealthCheck Check()
        {
            var bannedUntil = _configService.AniDbBannedUntil;

            if (bannedUntil <= DateTime.UtcNow)
            {
                return new HealthCheck(GetType());
            }

            return new HealthCheck(GetType(),
                HealthCheckResult.Error,
                HealthCheckReason.AniDbBanned,
                _localizationService.GetLocalizedString("AniDbBannedHealthCheckMessage", new Dictionary<string, object> { { "until", bannedUntil.ToString("u") } }));
        }
    }
}
