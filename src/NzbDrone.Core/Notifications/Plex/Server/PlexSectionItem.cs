using System.Collections.Generic;
using Newtonsoft.Json;

namespace NzbDrone.Core.Notifications.Plex.Server
{
    public class PlexSectionItem
    {
        public PlexSectionItem()
        {
            Locations = new List<PlexSectionLocation>();
            Media = new List<PlexMedia>();
        }

        [JsonProperty("ratingKey")]
        public string Id { get; set; }

        public string Title { get; set; }
        public int Year { get; set; }
        public string Guid { get; set; }

        // Folders of a show
        [JsonProperty("Location")]
        public List<PlexSectionLocation> Locations { get; set; }

        // Files of an episode or movie
        public List<PlexMedia> Media { get; set; }
    }

    public class PlexMedia
    {
        public PlexMedia()
        {
            Parts = new List<PlexMediaPart>();
        }

        [JsonProperty("Part")]
        public List<PlexMediaPart> Parts { get; set; }
    }

    public class PlexMediaPart
    {
        public string File { get; set; }
    }

    public class PlexSectionResponse
    {
        [JsonProperty("Metadata")]
        public List<PlexSectionItem> Items { get; set; }

        public PlexSectionResponse()
        {
            Items = new List<PlexSectionItem>();
        }
    }

    public class PlexSectionResponseLegacy
    {
        [JsonProperty("_children")]
        public List<PlexSectionItem> Items { get; set; }

        public PlexSectionResponseLegacy()
        {
            Items = new List<PlexSectionItem>();
        }
    }
}
