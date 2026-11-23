using System.Collections.Generic;
using Kawarr.Api.V3.Series;

namespace Kawarr.Api.V3.SeasonPass
{
    public class SeasonPassSeriesResource
    {
        public int Id { get; set; }
        public bool? Monitored { get; set; }
        public List<SeasonResource> Seasons { get; set; }
    }
}
