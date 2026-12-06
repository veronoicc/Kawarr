using System;
using System.Collections.Generic;
using System.Net.Http;
using NzbDrone.Common.Http;

namespace NzbDrone.Core.ImportLists.AniList.List
{
    public class AniListRequestGenerator : IImportListRequestGenerator
    {
        public AniListSettings Settings { get; set; }

        public bool TrackCompleted { get; set; }

        public bool TrackDropped { get; set; }

        public ImportListPageableRequestChain GetListItems()
        {
            return GetListItems(1);
        }

        public ImportListPageableRequestChain GetListItems(int page)
        {
            var pageableRequests = new ImportListPageableRequestChain();

            pageableRequests.Add(GetRequestList(page));

            return pageableRequests;
        }

        public ImportListRequest GetRequest(int page = 1)
        {
            var request = new ImportListRequest(Settings.BaseUrl.Trim(), HttpAccept.Json);
            request.HttpRequest.Method = HttpMethod.Post;
            request.HttpRequest.Headers.ContentType = "application/json";
            request.HttpRequest.SetContent(AniListAPI.BuildQuery(AniListQuery.QueryList, new
            {
                id = Settings.Username,
                statusType = BuildStatusFilter(),
                page
            }));

            // AniList allows ~30 requests/minute; every list shares one budget.
            request.HttpRequest.RateLimit = TimeSpan.FromMilliseconds(2000);
            request.HttpRequest.RateLimitKey = "anilist";

            return request;
        }

        protected IEnumerable<ImportListRequest> GetRequestList(int page = 1)
        {
            yield return GetRequest(page);
        }

        private List<string> BuildStatusFilter()
        {
            var filters = new List<string>();

            if (Settings.ImportCompleted || TrackCompleted)
            {
                filters.Add(MediaListStatus.Completed);
            }

            if (Settings.ImportCurrent)
            {
                filters.Add(MediaListStatus.Current);
            }

            if (Settings.ImportDropped || TrackDropped)
            {
                filters.Add(MediaListStatus.Dropped);
            }

            if (Settings.ImportPaused)
            {
                filters.Add(MediaListStatus.Paused);
            }

            if (Settings.ImportPlanning)
            {
                filters.Add(MediaListStatus.Planning);
            }

            if (Settings.ImportRepeating)
            {
                filters.Add(MediaListStatus.Repeating);
            }

            return filters;
        }
    }
}
