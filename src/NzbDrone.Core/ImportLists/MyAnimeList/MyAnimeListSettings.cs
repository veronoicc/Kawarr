using System;
using FluentValidation;
using NzbDrone.Core.Annotations;
using NzbDrone.Core.Validation;

namespace NzbDrone.Core.ImportLists.MyAnimeList
{
    public class MalSettingsValidator : AbstractValidator<MyAnimeListSettings>
    {
        public MalSettingsValidator()
        {
            RuleFor(c => c.BaseUrl).ValidRootUrl();
            RuleFor(c => c.Username).NotEmpty();

            RuleFor(c => c.MinimumScore)
                .InclusiveBetween(0, 10)
                .WithMessage("Must be between 0 and 10");

            RuleFor(c => c.ListStatus).Custom((status, context) =>
            {
                if (!Enum.IsDefined(typeof(MyAnimeListStatus), status))
                {
                    context.AddFailure($"Invalid status: {status}");
                }
            });
        }
    }

    public class MyAnimeListSettings : ImportListSettingsBase<MyAnimeListSettings>
    {
        private static readonly MalSettingsValidator Validator = new();

        public override string BaseUrl { get; set; }  = "https://api.myanimelist.net/v2";

        [FieldDefinition(0, Label = "Username", HelpText = "ImportListsMyAnimeListSettingsUsernameHelpText")]
        public string Username { get; set; }

        [FieldDefinition(1, Label = "ImportListsMyAnimeListSettingsListStatus", Type = FieldType.Select, SelectOptions = typeof(MyAnimeListStatus), HelpText = "ImportListsMyAnimeListSettingsListStatusHelpText")]
        public int ListStatus { get; set; }

        [FieldDefinition(2, Label = "ImportListsMyAnimeListSettingsScore", HelpText = "ImportListsMyAnimeListSettingsScoreHelpText")]
        public int MinimumScore { get; set; } = 0;

        public override NzbDroneValidationResult Validate()
        {
            return new NzbDroneValidationResult(Validator.Validate(this));
        }
    }
}
