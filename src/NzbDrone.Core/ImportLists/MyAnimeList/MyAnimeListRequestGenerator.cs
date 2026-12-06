using System;
using System.Collections.Generic;
using NzbDrone.Common.Http;

namespace NzbDrone.Core.ImportLists.MyAnimeList
{
    public class MyAnimeListRequestGenerator : IImportListRequestGenerator
    {
        public MyAnimeListSettings Settings { get; set; }

        // MalClientId from the metadata source settings; MAL answers public lists to any client id.
        public string ClientId { get; set; }

        public bool TrackCompleted { get; set; }

        public bool TrackDropped { get; set; }

        internal static readonly Dictionary<MyAnimeListStatus, string> StatusMapping = new Dictionary<MyAnimeListStatus, string>
        {
            { MyAnimeListStatus.Watching, "watching" },
            { MyAnimeListStatus.Completed, "completed" },
            { MyAnimeListStatus.OnHold, "on_hold" },
            { MyAnimeListStatus.Dropped, "dropped" },
            { MyAnimeListStatus.PlanToWatch, "plan_to_watch" },
        };

        public virtual ImportListPageableRequestChain GetListItems()
        {
            var pageableReq = new ImportListPageableRequestChain();

            var status = (MyAnimeListStatus)Settings.ListStatus;

            pageableReq.Add(GetSeriesRequest(status));

            // Tracked completed/dropped entries live in other MAL status lists; "All" already includes them.
            if (status != MyAnimeListStatus.All)
            {
                if (TrackCompleted && status != MyAnimeListStatus.Completed)
                {
                    pageableReq.Add(GetSeriesRequest(MyAnimeListStatus.Completed));
                }

                if (TrackDropped && status != MyAnimeListStatus.Dropped)
                {
                    pageableReq.Add(GetSeriesRequest(MyAnimeListStatus.Dropped));
                }
            }

            return pageableReq;
        }

        private IEnumerable<ImportListRequest> GetSeriesRequest(MyAnimeListStatus status)
        {
            var requestBuilder = new HttpRequestBuilder(Settings.BaseUrl.Trim());

            requestBuilder.Resource($"users/{Uri.EscapeDataString(Settings.Username.Trim())}/animelist");
            requestBuilder.AddQueryParam("fields", "list_status");
            requestBuilder.AddQueryParam("limit", "1000");
            requestBuilder.Accept(HttpAccept.Json);

            if (status != MyAnimeListStatus.All && StatusMapping.TryGetValue(status, out var statusName))
            {
                requestBuilder.AddQueryParam("status", statusName);
            }

            var httpReq = new ImportListRequest(requestBuilder.Build());

            httpReq.HttpRequest.Headers.Add("X-MAL-CLIENT-ID", ClientId);

            yield return httpReq;
        }
    }
}
