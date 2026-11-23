using FluentValidation;
using NzbDrone.Core.Annotations;
using NzbDrone.Core.Validation;

namespace NzbDrone.Core.Notifications.KitsuProgress
{
    public class KitsuProgressSettingsValidator : AbstractValidator<KitsuProgressSettings>
    {
        public KitsuProgressSettingsValidator()
        {
            RuleFor(c => c.Username).NotEmpty();
            RuleFor(c => c.Password).NotEmpty();
        }
    }

    public class KitsuProgressSettings : NotificationSettingsBase<KitsuProgressSettings>, IProgressTargetSettings
    {
        private static readonly KitsuProgressSettingsValidator Validator = new();

        [FieldDefinition(0, Label = "NotificationsKitsuProgressSettingsUsername", Privacy = PrivacyLevel.UserName, HelpText = "NotificationsKitsuProgressSettingsUsernameHelpText")]
        public string Username { get; set; }

        [FieldDefinition(1, Label = "Password", Type = FieldType.Password, Privacy = PrivacyLevel.Password)]
        public string Password { get; set; }

        public override NzbDroneValidationResult Validate()
        {
            return new NzbDroneValidationResult(Validator.Validate(this));
        }
    }
}
