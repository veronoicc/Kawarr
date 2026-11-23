// Ported from Prowlarr's AnimeBytes definition (GPLv3).
using System.Collections.Generic;
using System.Net;
using NzbDrone.Common.Http;
using NzbDrone.Core.IndexerSearch.Definitions;

namespace NzbDrone.Core.Indexers.AnimeBytes
{
    public class AnimeBytesRequestGenerator : IIndexerRequestGenerator
    {
        public AnimeBytesSettings Settings { get; set; }

        public virtual IndexerPageableRequestChain GetRecentRequests()
        {
            var pageableRequests = new IndexerPageableRequestChain();

            pageableRequests.Add(GetRequest(string.Empty));

            return pageableRequests;
        }

        // The scrape API can't search by episode number, so episode and season searches use the title only.
        public virtual IndexerPageableRequestChain GetSearchRequests(AnimeEpisodeSearchCriteria searchCriteria)
        {
            var pageableRequests = new IndexerPageableRequestChain();

            foreach (var title in searchCriteria.SceneTitles)
            {
                pageableRequests.Add(GetRequest(title));
            }

            return pageableRequests;
        }

        public virtual IndexerPageableRequestChain GetSearchRequests(AnimeSeasonSearchCriteria searchCriteria)
        {
            var pageableRequests = new IndexerPageableRequestChain();

            foreach (var title in searchCriteria.SceneTitles)
            {
                pageableRequests.Add(GetRequest(title));
            }

            return pageableRequests;
        }

        private IEnumerable<IndexerRequest> GetRequest(string term)
        {
            var url = $"{Settings.BaseUrl.TrimEnd('/')}/scrape.php" +
                      $"?username={WebUtility.UrlEncode(Settings.Username)}" +
                      $"&torrent_pass={WebUtility.UrlEncode(Settings.Passkey)}" +
                      "&sort=grouptime&way=desc&type=anime" +
                      $"&searchstr={WebUtility.UrlEncode(term)}" +
                      $"&limit={(term.Length > 0 ? 50 : 20)}";

            if (Settings.FreeleechOnly)
            {
                url += "&freeleech=1";
            }

            if (Settings.ExcludeHentai)
            {
                url += "&hentai=0";
            }

            yield return new IndexerRequest(url, HttpAccept.Json);
        }
    }
}
