using NzbDrone.Core.Tv;

namespace Sonarr.Api.V5.Series;

public class AlternateTitleResource
{
    public string? Title { get; set; }
    public string? Language { get; set; }
    public AnimeTitleType Type { get; set; }
}
