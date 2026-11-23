// Ported from Prowlarr's Anidex definition (GPLv3).
using System.Collections.Generic;
using System.Net;
using NzbDrone.Common.Http;
using NzbDrone.Core.IndexerSearch.Definitions;

namespace NzbDrone.Core.Indexers.Anidex
{
    public class AnidexRequestGenerator : IIndexerRequestGenerator
    {
        public AnidexSettings Settings { get; set; }

        public virtual IndexerPageableRequestChain GetRecentRequests()
        {
            var pageableRequests = new IndexerPageableRequestChain();

            pageableRequests.Add(GetRequest(string.Empty));

            return pageableRequests;
        }

        public virtual IndexerPageableRequestChain GetSearchRequests(AnimeEpisodeSearchCriteria searchCriteria)
        {
            var pageableRequests = new IndexerPageableRequestChain();

            foreach (var title in searchCriteria.SceneTitles)
            {
                pageableRequests.Add(GetRequest($"{title} {searchCriteria.EpisodeText}".Trim()));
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
            // Anime categories only: 1 = Sub, 2 = Raw, 3 = Dub
            var url = $"{Settings.BaseUrl.TrimEnd('/')}/?page=search&s=upload_timestamp&o=desc&group_id=0&id=1,2,3";

            if (Settings.AuthorisedOnly)
            {
                url += "&a=1";
            }

            yield return new IndexerRequest($"{url}&q={WebUtility.UrlEncode(term)}", HttpAccept.Html);
        }
    }
}
