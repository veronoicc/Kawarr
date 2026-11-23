using NzbDrone.Core.Configuration;
using NzbDrone.Core.Configuration.Events;
using NzbDrone.Core.Localization;
using NzbDrone.Core.Tv;
using NzbDrone.Core.Tv.Events;

namespace NzbDrone.Core.HealthCheck.Checks
{
    [CheckOn(typeof(ConfigSavedEvent))]
    [CheckOn(typeof(SeriesUpdatedEvent))]
    [CheckOn(typeof(SeriesDeletedEvent), CheckOnCondition.FailedOnly)]
    public class AnimeScheduleNotConfiguredCheck : HealthCheckBase
    {
        private readonly IConfigService _configService;
        private readonly ISeriesService _seriesService;

        public AnimeScheduleNotConfiguredCheck(IConfigService configService, ISeriesService seriesService, ILocalizationService localizationService)
            : base(localizationService)
        {
            _configService = configService;
            _seriesService = seriesService;
        }

        public override HealthCheck Check()
        {
            if (!string.IsNullOrWhiteSpace(_configService.AnimeScheduleToken) || _seriesService.GetSeriesByStatus(SeriesStatusType.Continuing).Count == 0)
            {
                return new HealthCheck(GetType());
            }

            return new HealthCheck(GetType(),
                HealthCheckResult.Notice,
                HealthCheckReason.AnimeScheduleNotConfigured,
                _localizationService.GetLocalizedString("AnimeScheduleNotConfiguredHealthCheckMessage"),
                "#animeschedule");
        }
    }
}
