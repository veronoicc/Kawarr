using Kawarr.Http.REST;
using NzbDrone.Core.Configuration;

namespace Kawarr.Api.V5.Settings;

public class DownloadClientSettingsResource : RestResource
{
    public string? DownloadClientWorkingFolders { get; set; }
    public bool EnableCompletedDownloadHandling { get; set; }
    public bool AutoRedownloadFailed { get; set; }
    public bool AutoRedownloadFailedFromInteractiveSearch { get; set; }
}

public static class DownloadClientSettingsResourceMapper
{
    public static DownloadClientSettingsResource ToResource(IConfigService model)
    {
        return new DownloadClientSettingsResource
        {
            DownloadClientWorkingFolders = model.DownloadClientWorkingFolders,
            EnableCompletedDownloadHandling = model.EnableCompletedDownloadHandling,
            AutoRedownloadFailed = model.AutoRedownloadFailed,
            AutoRedownloadFailedFromInteractiveSearch = model.AutoRedownloadFailedFromInteractiveSearch
        };
    }
}
