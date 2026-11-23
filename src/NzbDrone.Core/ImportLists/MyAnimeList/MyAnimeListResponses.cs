using System.Collections.Generic;
using Newtonsoft.Json;

namespace NzbDrone.Core.ImportLists.MyAnimeList
{
    public class MyAnimeListResponse
    {
        [JsonProperty("data")]
        public List<MyAnimeListItem> Animes { get; set; }
    }

    public class MyAnimeListItem
    {
        [JsonProperty("node")]
        public MyAnimeListItemInfo AnimeListInfo { get; set; }

        [JsonProperty("list_status")]
        public MyAnimeListStatusResult ListStatus { get; set; }
    }

    public class MyAnimeListStatusResult
    {
        public string Status { get; set; }
        public int Score { get; set; }
    }

    public class MyAnimeListItemInfo
    {
        public int Id { get; set; }
        public string Title { get; set; }
    }
}
