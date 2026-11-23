using FluentValidation;
using Newtonsoft.Json;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Annotations;
using NzbDrone.Core.Validation;

namespace NzbDrone.Core.Notifications.Emby
{
    public class MediaBrowserSettingsValidator : AbstractValidator<MediaBrowserSettings>
    {
        public MediaBrowserSettingsValidator()
        {
            RuleFor(c => c.Host).ValidHost();
            RuleFor(c => c.ApiKey).NotEmpty();
            RuleFor(c => c.MapFrom).NotEmpty().Unless(c => c.MapTo.IsNullOrWhiteSpace());
            RuleFor(c => c.MapTo).NotEmpty().Unless(c => c.MapFrom.IsNullOrWhiteSpace());
            RuleFor(c => c.UrlBase).ValidUrlBase();
            RuleFor(c => c.UserId).NotEmpty().When(c => c.SyncWatchOrderPlaylists);
        }
    }

    public class MediaBrowserSettings : NotificationSettingsBase<MediaBrowserSettings>
    {
        private static readonly MediaBrowserSettingsValidator Validator = new();

        public MediaBrowserSettings()
        {
            Port = 8096;
            UpdateLibrary = true;
        }

        [FieldDefinition(0, Label = "Host")]
        public string Host { get; set; }

        [FieldDefinition(1, Label = "Port")]
        public int Port { get; set; }

        [FieldDefinition(2, Label = "UseSsl", Type = FieldType.Checkbox, HelpText = "NotificationsSettingsUseSslHelpText")]
        [FieldToken(TokenField.HelpText, "UseSsl", "serviceName", "Emby/Jellyfin")]
        public bool UseSsl { get; set; }

        [FieldDefinition(3, Label = "UrlBase", Type = FieldType.Textbox, HelpText = "ConnectionSettingsUrlBaseHelpText")]
        [FieldToken(TokenField.HelpText, "UrlBase", "connectionName", "Emby/Jellyfin")]
        [FieldToken(TokenField.HelpText, "UrlBase", "url", "http://[host]:[port]/[urlBase]/mediabrowser")]
        public string UrlBase { get; set; }

        [FieldDefinition(4, Label = "ApiKey", Privacy = PrivacyLevel.ApiKey)]
        public string ApiKey { get; set; }

        [FieldDefinition(5, Label = "NotificationsEmbySettingsSendNotifications", HelpText = "NotificationsEmbySettingsSendNotificationsHelpText", Type = FieldType.Checkbox)]
        public bool Notify { get; set; }

        [FieldDefinition(6, Label = "NotificationsSettingsUpdateLibrary", HelpText = "NotificationsEmbySettingsUpdateLibraryHelpText", Type = FieldType.Checkbox)]
        public bool UpdateLibrary { get; set; }

        [FieldDefinition(7, Label = "NotificationsSettingsUpdateMapPathsFrom", HelpText = "NotificationsSettingsUpdateMapPathsFromSeriesHelpText", Type = FieldType.Textbox)]
        [FieldToken(TokenField.HelpText, "NotificationsSettingsUpdateMapPathsFrom", "serviceName", "Emby/Jellyfin")]
        public string MapFrom { get; set; }

        [FieldDefinition(8, Label = "NotificationsSettingsUpdateMapPathsTo", HelpText = "NotificationsSettingsUpdateMapPathsToSeriesHelpText", Type = FieldType.Textbox)]
        [FieldToken(TokenField.HelpText, "NotificationsSettingsUpdateMapPathsTo", "serviceName", "Emby/Jellyfin")]
        public string MapTo { get; set; }

        [FieldDefinition(9, Label = "NotificationsSettingsSyncCollections", HelpText = "NotificationsSettingsSyncCollectionsHelpText", Type = FieldType.Checkbox)]
        [FieldToken(TokenField.HelpText, "NotificationsSettingsSyncCollections", "serviceName", "Emby/Jellyfin")]
        public bool SyncCollections { get; set; }

        [FieldDefinition(10, Label = "NotificationsSettingsSyncWatchOrderPlaylists", HelpText = "NotificationsSettingsSyncWatchOrderPlaylistsHelpText", Type = FieldType.Checkbox)]
        [FieldToken(TokenField.HelpText, "NotificationsSettingsSyncWatchOrderPlaylists", "serviceName", "Emby/Jellyfin")]
        public bool SyncWatchOrderPlaylists { get; set; }

        [FieldDefinition(11, Label = "NotificationsSettingsUserId", HelpText = "NotificationsSettingsUserIdHelpText", Type = FieldType.Textbox)]
        [FieldToken(TokenField.HelpText, "NotificationsSettingsUserId", "serviceName", "Emby/Jellyfin")]
        public string UserId { get; set; }

        [JsonIgnore]
        public string Address => $"{Host.ToUrlHost()}:{Port}{UrlBase}";

        public bool IsValid => !string.IsNullOrWhiteSpace(Host) && Port > 0;

        public override NzbDroneValidationResult Validate()
        {
            return new NzbDroneValidationResult(Validator.Validate(this));
        }
    }
}
