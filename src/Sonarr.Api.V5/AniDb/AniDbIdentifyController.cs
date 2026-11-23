using System.Net.Sockets;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using NzbDrone.Common.Disk;
using NzbDrone.Core.MetadataSource.AniDb;
using NzbDrone.Core.Tv;
using Sonarr.Http;
using Sonarr.Http.REST;

namespace Sonarr.Api.V5.AniDb;

[V5ApiController("anidb/identify")]
public class AniDbIdentifyController : Controller
{
    private readonly IAniDbUdpClient _udpClient;
    private readonly IDiskProvider _diskProvider;
    private readonly ISeriesService _seriesService;
    private readonly IEpisodeService _episodeService;

    public AniDbIdentifyController(IAniDbUdpClient udpClient, IDiskProvider diskProvider, ISeriesService seriesService, IEpisodeService episodeService)
    {
        _udpClient = udpClient;
        _diskProvider = diskProvider;
        _seriesService = seriesService;
        _episodeService = episodeService;
    }

    [HttpPost]
    [Consumes("application/json")]
    [Produces("application/json")]
    public Results<Ok<AniDbIdentifyResource>, NotFound> Identify([FromBody] AniDbIdentifyRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Path) || !_diskProvider.FileExists(request.Path))
        {
            throw new BadRequestException("File does not exist");
        }

        AniDbFileInfo info;

        try
        {
            var size = _diskProvider.GetFileSize(request.Path);

            info = _udpClient.IdentifyFile(size, Ed2kHasher.ComputeHex(request.Path));
        }
        catch (Exception ex) when (ex is AniDbException or IOException or SocketException or TimeoutException or UnauthorizedAccessException)
        {
            throw new BadRequestException(ex.Message);
        }

        if (info == null)
        {
            return TypedResults.NotFound();
        }

        var series = _seriesService.FindByAniDbId(info.Aid);
        var episode = series == null ? null : _episodeService.GetEpisodeBySeries(series.Id).FirstOrDefault(e => e.AniDbEpisodeId == info.Eid);

        return TypedResults.Ok(new AniDbIdentifyResource
        {
            AniDbId = info.Aid,
            AniDbEpisodeId = info.Eid,
            SeriesId = series?.Id,
            EpisodeId = episode?.Id
        });
    }
}

public class AniDbIdentifyRequest
{
    public string? Path { get; set; }
}

public class AniDbIdentifyResource
{
    public int AniDbId { get; set; }
    public int AniDbEpisodeId { get; set; }
    public int? SeriesId { get; set; }
    public int? EpisodeId { get; set; }
}
