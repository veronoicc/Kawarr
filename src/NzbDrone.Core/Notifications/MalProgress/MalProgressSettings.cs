using System;
using FluentValidation;
using NzbDrone.Core.Annotations;
using NzbDrone.Core.Validation;

namespace NzbDrone.Core.Notifications.MalProgress
{
    public class MalProgressSettingsValidator : AbstractValidator<MalProgressSettings>
    {
        public MalProgressSettingsValidator()
        {
            RuleFor(c => c.AccessToken).NotEmpty();
            RuleFor(c => c.RefreshToken).NotEmpty();
            RuleFor(c => c.Expires).NotEmpty();
        }
    }

    public class MalProgressSettings : NotificationSettingsBase<MalProgressSettings>, IProgressTargetSettings
    {
        private static readonly MalProgressSettingsValidator Validator = new();

        public MalProgressSettings()
        {
            SignIn = "startOAuth";
        }

        [FieldDefinition(0, Label = "NotificationsMalProgressSettingsAccessToken", Type = FieldType.Textbox, Hidden = HiddenType.Hidden)]
        public string AccessToken { get; set; }

        [FieldDefinition(1, Label = "NotificationsMalProgressSettingsRefreshToken", Type = FieldType.Textbox, Hidden = HiddenType.Hidden)]
        public string RefreshToken { get; set; }

        [FieldDefinition(2, Label = "NotificationsMalProgressSettingsExpires", Type = FieldType.Textbox, Hidden = HiddenType.Hidden)]
        public DateTime Expires { get; set; }

        [FieldDefinition(3, Label = "NotificationsMalProgressSettingsAuthenticateWithMal", Type = FieldType.OAuth, HelpText = "NotificationsMalProgressSettingsAuthenticateWithMalHelpText")]
        public string SignIn { get; set; }

        public override NzbDroneValidationResult Validate()
        {
            return new NzbDroneValidationResult(Validator.Validate(this));
        }
    }
}
