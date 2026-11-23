using System.Collections.Generic;
using Kawarr.Api.V3.CustomFormats;
using Kawarr.Api.V3.Episodes;
using Kawarr.Api.V3.Series;
using Kawarr.Http.REST;
using NzbDrone.Core.Languages;

namespace Kawarr.Api.V3.Parse
{
    public class ParseResource : RestResource
    {
        public string Title { get; set; }
        public ParsedEpisodeInfoResource ParsedEpisodeInfo { get; set; }
        public SeriesResource Series { get; set; }
        public List<EpisodeResource> Episodes { get; set; }
        public List<Language> Languages { get; set; }
        public List<CustomFormatResource> CustomFormats { get; set; }
        public int CustomFormatScore { get; set; }
    }
}
