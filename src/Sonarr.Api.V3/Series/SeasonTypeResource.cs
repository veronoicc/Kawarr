using System.Collections.Generic;

namespace Sonarr.Api.V3.Series
{
    // Kept only so the v3 JSON shape of `seasonTypes` stays stable; Kawarr always reports an empty list.
    public class SeasonTypeResource
    {
        public string Name { get; set; }
        public string Type { get; set; }
        public List<int> SeasonNumbers { get; set; }
        public int EpisodeCount { get; set; }
    }
}
