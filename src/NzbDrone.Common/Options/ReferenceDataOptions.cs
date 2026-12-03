namespace NzbDrone.Common.Options;

// Source URLs of the reference datasets downloaded on start; overridable via Kawarr__ReferenceData__<Name> (the integration tests point them at a local server).
public class ReferenceDataOptions
{
    public string AniDbTitlesUrl { get; set; } = "https://anidb.net/api/anime-titles.xml.gz";
    public string OfflineDatabaseUrl { get; set; } = "https://github.com/manami-project/anime-offline-database/releases/latest/download/anime-offline-database-minified.json";
    public string FribbUrl { get; set; } = "https://raw.githubusercontent.com/Fribb/anime-lists/master/anime-list-full.json";
    public string AnimeListsUrl { get; set; } = "https://raw.githubusercontent.com/Anime-Lists/anime-lists/master/anime-list-master.xml";
    public string AniDbHttpApiUrl { get; set; } = "http://api.anidb.net:9001/httpapi";
    public string CommunityDataUrl { get; set; } = "https://git.sapphic.world/Kawarr/kawarr-data/raw/branch/main/";
}
