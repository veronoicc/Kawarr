// Ported from Prowlarr's BakaBT definition (GPLv3).
using System.Collections.Generic;
using System.Net;
using NzbDrone.Common.Http;
using NzbDrone.Core.IndexerSearch.Definitions;

namespace NzbDrone.Core.Indexers.BakaBT
{
    public class BakaBTRequestGenerator : IIndexerRequestGenerator
    {
        public BakaBTSettings Settings { get; set; }

        public virtual IndexerPageableRequestChain GetRecentRequests()
        {
            var pageableRequests = new IndexerPageableRequestChain();

            pageableRequests.Add(GetRequest(string.Empty));

            return pageableRequests;
        }

        // BakaBT lists whole series; it can't search by episode number, so episode and season searches use the title only.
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
            var adult = Settings.AdultContent ? "&hentai=1" : string.Empty;

            yield return new IndexerRequest($"{Settings.BaseUrl.TrimEnd('/')}/browse.php?only=0{adult}&incomplete=1&lossless=1&hd=1&multiaudio=1&bonus=1&reorder=1&q={WebUtility.UrlEncode(term)}", HttpAccept.Html);
        }
    }
}
