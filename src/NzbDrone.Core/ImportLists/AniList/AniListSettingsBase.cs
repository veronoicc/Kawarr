using FluentValidation;
using NzbDrone.Core.Validation;

namespace NzbDrone.Core.ImportLists.AniList
{
    public class AniListSettingsBaseValidator<TSettings> : AbstractValidator<TSettings>
    where TSettings : AniListSettingsBase<TSettings>
    {
        public AniListSettingsBaseValidator()
        {
            RuleFor(c => c.BaseUrl).ValidRootUrl();
        }
    }

    public class AniListSettingsBase<TSettings> : ImportListSettingsBase<TSettings>
        where TSettings : AniListSettingsBase<TSettings>
    {
        private static readonly AniListSettingsBaseValidator<TSettings> Validator = new();

        public override string BaseUrl { get; set; } = "https://graphql.anilist.co";

        public override NzbDroneValidationResult Validate()
        {
            return new NzbDroneValidationResult(Validator.Validate((TSettings)this));
        }
    }
}
