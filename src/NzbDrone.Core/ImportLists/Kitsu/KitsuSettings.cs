using System;
using FluentValidation;
using NzbDrone.Core.Annotations;
using NzbDrone.Core.Validation;

namespace NzbDrone.Core.ImportLists.Kitsu
{
    public class KitsuSettingsValidator : AbstractValidator<KitsuSettings>
    {
        public KitsuSettingsValidator()
        {
            RuleFor(c => c.BaseUrl).ValidRootUrl();
            RuleFor(c => c.Username).NotEmpty();

            RuleFor(c => c.ListStatus).Custom((status, context) =>
            {
                if (!Enum.IsDefined(typeof(KitsuStatus), status))
                {
                    context.AddFailure($"Invalid status: {status}");
                }
            });
        }
    }

    public class KitsuSettings : ImportListSettingsBase<KitsuSettings>
    {
        private static readonly KitsuSettingsValidator Validator = new();

        public override string BaseUrl { get; set; } = "https://kitsu.io/api/edge";

        [FieldDefinition(0, Label = "Username", HelpText = "ImportListsKitsuSettingsUsernameHelpText")]
        public string Username { get; set; }

        [FieldDefinition(1, Label = "ImportListsKitsuSettingsListStatus", Type = FieldType.Select, SelectOptions = typeof(KitsuStatus), HelpText = "ImportListsKitsuSettingsListStatusHelpText")]
        public int ListStatus { get; set; } = (int)KitsuStatus.Current;

        public override NzbDroneValidationResult Validate()
        {
            return new NzbDroneValidationResult(Validator.Validate(this));
        }
    }
}
