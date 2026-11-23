// Ported from Prowlarr's SubsPlease definition (GPLv3).
using System.Collections.Generic;
using System.Net;
using NzbDrone.Common.Http;
using NzbDrone.Core.IndexerSearch.Definitions;

namespace NzbDrone.Core.Indexers.SubsPlease
{
    public class SubsPleaseRequestGenerator : IIndexerRequestGenerator
    {
        public SubsPleaseSettings Settings { get; set; }

        public virtual IndexerPageableRequestChain GetRecentRequests()
        {
            var pageableRequests = new IndexerPageableRequestChain();

            pageableRequests.Add(GetRequest("f=latest&tz=UTC"));

            return pageableRequests;
        }

        public virtual IndexerPageableRequestChain GetSearchRequests(AnimeEpisodeSearchCriteria searchCriteria)
        {
            var pageableRequests = new IndexerPageableRequestChain();

            foreach (var title in searchCriteria.SceneTitles)
            {
                pageableRequests.Add(GetSearchRequest($"{title} {searchCriteria.EpisodeText}".Trim()));
            }

            return pageableRequests;
        }

        public virtual IndexerPageableRequestChain GetSearchRequests(AnimeSeasonSearchCriteria searchCriteria)
        {
            var pageableRequests = new IndexerPageableRequestChain();

            foreach (var title in searchCriteria.SceneTitles)
            {
                pageableRequests.Add(GetSearchRequest(title));
            }

            return pageableRequests;
        }

        private IEnumerable<IndexerRequest> GetSearchRequest(string term)
        {
            return GetRequest($"f=search&tz=UTC&s={WebUtility.UrlEncode(term)}");
        }

        private IEnumerable<IndexerRequest> GetRequest(string query)
        {
            yield return new IndexerRequest($"{Settings.BaseUrl.TrimEnd('/')}/api/?{query}", HttpAccept.Json);
        }
    }
}
