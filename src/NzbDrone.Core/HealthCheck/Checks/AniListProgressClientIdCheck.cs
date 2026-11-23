using System.Linq;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.Configuration.Events;
using NzbDrone.Core.Localization;
using NzbDrone.Core.Notifications;
using NzbDrone.Core.Notifications.AniListProgress;
using NzbDrone.Core.ThingiProvider.Events;

namespace NzbDrone.Core.HealthCheck.Checks
{
    [CheckOn(typeof(ConfigSavedEvent))]
    [CheckOn(typeof(ProviderAddedEvent<INotification>))]
    [CheckOn(typeof(ProviderUpdatedEvent<INotification>))]
    [CheckOn(typeof(ProviderDeletedEvent<INotification>))]
    public class AniListProgressClientIdCheck : HealthCheckBase
    {
        private readonly INotificationFactory _notificationFactory;
        private readonly IConfigService _configService;

        public AniListProgressClientIdCheck(INotificationFactory notificationFactory, IConfigService configService, ILocalizationService localizationService)
            : base(localizationService)
        {
            _notificationFactory = notificationFactory;
            _configService = configService;
        }

        public override HealthCheck Check()
        {
            if (!string.IsNullOrWhiteSpace(_configService.AniListClientId) || !_notificationFactory.GetAvailableProviders().Any(n => n is AniListProgress))
            {
                return new HealthCheck(GetType());
            }

            return new HealthCheck(GetType(),
                HealthCheckResult.Warning,
                HealthCheckReason.AniListProgressClientIdMissing,
                _localizationService.GetLocalizedString("AniListProgressClientIdMissingHealthCheckMessage"));
        }
    }
}
