using System;
using System.Collections.Generic;
using Equ;
using FluentValidation;
using NzbDrone.Core.Annotations;
using NzbDrone.Core.Languages;
using NzbDrone.Core.Validation;

namespace NzbDrone.Core.Indexers.AnimeBytes
{
    public class AnimeBytesSettingsValidator : AbstractValidator<AnimeBytesSettings>
    {
        public AnimeBytesSettingsValidator()
        {
            RuleFor(c => c.BaseUrl).ValidRootUrl();
            RuleFor(c => c.Username).NotEmpty();
            RuleFor(c => c.Passkey).NotEmpty()
                .Must(x => x.Length is 32 or 48 or 56)
                .WithMessage("Passkey length must be 32, 48 or 56");

            RuleFor(c => c.SeedCriteria).SetValidator(_ => new SeedCriteriaSettingsValidator());
        }
    }

    public class AnimeBytesSettings : PropertywiseEquatable<AnimeBytesSettings>, ITorrentIndexerSettings
    {
        private static readonly AnimeBytesSettingsValidator Validator = new();

        public AnimeBytesSettings()
        {
            BaseUrl = "https://animebytes.tv/";
            Username = "";
            Passkey = "";
            UseFilenameForSingleEpisodes = true;
            AddJapaneseTitle = true;
            AddRomajiTitle = true;
            AddAlternativeTitle = true;
            MinimumSeeders = IndexerDefaults.MINIMUM_SEEDERS;
            MultiLanguages = Array.Empty<int>();
            FailDownloads = Array.Empty<int>();
        }

        [FieldDefinition(0, Label = "IndexerSettingsWebsiteUrl")]
        public string BaseUrl { get; set; }

        [FieldDefinition(1, Label = "Username", Privacy = PrivacyLevel.UserName)]
        public string Username { get; set; }

        [FieldDefinition(2, Label = "IndexerSettingsPasskey", Type = FieldType.Password, Privacy = PrivacyLevel.ApiKey)]
        public string Passkey { get; set; }

        [FieldDefinition(3, Type = FieldType.Checkbox, Label = "IndexerSettingsFreeleechOnly", HelpText = "IndexerSettingsFreeleechOnlyHelpText")]
        public bool FreeleechOnly { get; set; }

        [FieldDefinition(4, Type = FieldType.Checkbox, Label = "IndexerSettingsExcludeRaw", HelpText = "IndexerSettingsExcludeRawHelpText")]
        public bool ExcludeRaw { get; set; }

        [FieldDefinition(5, Type = FieldType.Checkbox, Label = "IndexerSettingsExcludeHentai", HelpText = "IndexerSettingsExcludeHentaiHelpText")]
        public bool ExcludeHentai { get; set; }

        [FieldDefinition(6, Type = FieldType.Checkbox, Label = "IndexerSettingsUseFilenameForSingleEpisodes", HelpText = "IndexerSettingsUseFilenameForSingleEpisodesHelpText")]
        public bool UseFilenameForSingleEpisodes { get; set; }

        [FieldDefinition(7, Type = FieldType.Checkbox, Label = "IndexerSettingsAddJapaneseTitle", HelpText = "IndexerSettingsAddJapaneseTitleHelpText")]
        public bool AddJapaneseTitle { get; set; }

        [FieldDefinition(8, Type = FieldType.Checkbox, Label = "IndexerSettingsAddRomajiTitle", HelpText = "IndexerSettingsAddRomajiTitleHelpText")]
        public bool AddRomajiTitle { get; set; }

        [FieldDefinition(9, Type = FieldType.Checkbox, Label = "IndexerSettingsAddAlternativeTitle", HelpText = "IndexerSettingsAddAlternativeTitleHelpText")]
        public bool AddAlternativeTitle { get; set; }

        [FieldDefinition(10, Type = FieldType.Number, Label = "IndexerSettingsMinimumSeeders", HelpText = "IndexerSettingsMinimumSeedersHelpText")]
        public int MinimumSeeders { get; set; }

        [FieldDefinition(11)]
        public SeedCriteriaSettings SeedCriteria { get; set; } = new();

        [FieldDefinition(12, Type = FieldType.Checkbox, Label = "IndexerSettingsRejectBlocklistedTorrentHashes", HelpText = "IndexerSettingsRejectBlocklistedTorrentHashesHelpText")]
        public bool RejectBlocklistedTorrentHashesWhileGrabbing { get; set; }

        [FieldDefinition(13, Type = FieldType.Checkbox, Label = "IndexerSettingsRejectTorrentFilesWithBlockedExtensions", HelpText = "IndexerSettingsRejectTorrentFilesWithBlockedExtensionsHelpText")]
        public bool RejectTorrentFilesWithBlockedExtensionsWhileGrabbing { get; set; }

        [FieldDefinition(14, Type = FieldType.Select, SelectOptions = typeof(RealLanguageFieldConverter), Label = "IndexerSettingsMultiLanguageRelease", HelpText = "IndexerSettingsMultiLanguageReleaseHelpText")]
        public IEnumerable<int> MultiLanguages { get; set; }

        [FieldDefinition(15, Type = FieldType.Select, SelectOptions = typeof(FailDownloads), Label = "IndexerSettingsFailDownloads", HelpText = "IndexerSettingsFailDownloadsHelpText")]
        public IEnumerable<int> FailDownloads { get; set; }

        public NzbDroneValidationResult Validate()
        {
            return new NzbDroneValidationResult(Validator.Validate(this));
        }
    }
}
