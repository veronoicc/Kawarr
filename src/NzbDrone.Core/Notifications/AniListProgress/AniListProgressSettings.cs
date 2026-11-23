using FluentValidation;
using NzbDrone.Core.Annotations;
using NzbDrone.Core.Validation;

namespace NzbDrone.Core.Notifications.AniListProgress
{
    public class AniListProgressSettingsValidator : AbstractValidator<AniListProgressSettings>
    {
        public AniListProgressSettingsValidator()
        {
            RuleFor(c => c.AccessToken).NotEmpty();
        }
    }

    public class AniListProgressSettings : NotificationSettingsBase<AniListProgressSettings>, IProgressTargetSettings
    {
        private static readonly AniListProgressSettingsValidator Validator = new();

        [FieldDefinition(0, Label = "NotificationsAniListProgressSettingsAccessToken", Type = FieldType.Password, Privacy = PrivacyLevel.ApiKey, HelpText = "NotificationsAniListProgressSettingsAccessTokenHelpText", HelpLink = "https://anilist.co/settings/developer")]
        public string AccessToken { get; set; }

        public override NzbDroneValidationResult Validate()
        {
            return new NzbDroneValidationResult(Validator.Validate(this));
        }
    }
}
