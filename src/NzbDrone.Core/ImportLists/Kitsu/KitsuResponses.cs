using System.Collections.Generic;
using Newtonsoft.Json;

namespace NzbDrone.Core.ImportLists.Kitsu
{
    // JSON:API documents; only the members the import reads are modelled.
    public class KitsuDocument
    {
        public List<KitsuResource> Data { get; set; } = new();
        public List<KitsuResource> Included { get; set; } = new();
        public KitsuLinks Links { get; set; }
    }

    public class KitsuLinks
    {
        public string Next { get; set; }
    }

    public class KitsuResource
    {
        public string Id { get; set; }
        public string Type { get; set; }
        public KitsuAttributes Attributes { get; set; }
        public Dictionary<string, KitsuRelationship> Relationships { get; set; }
    }

    public class KitsuAttributes
    {
        public string CanonicalTitle { get; set; }
        public string ExternalSite { get; set; }
        public string ExternalId { get; set; }
        public string Status { get; set; }
        public int? Progress { get; set; }
        public bool Reconsuming { get; set; }
    }

    public class KitsuRelationship
    {
        // Data is an object for to-one and an array for to-many relationships.
        [JsonConverter(typeof(SingleOrArrayConverter))]
        public List<KitsuResourceId> Data { get; set; } = new();
    }

    public class KitsuResourceId
    {
        public string Id { get; set; }
        public string Type { get; set; }
    }

    public class SingleOrArrayConverter : JsonConverter
    {
        public override bool CanConvert(System.Type objectType) => objectType == typeof(List<KitsuResourceId>);

        public override object ReadJson(JsonReader reader, System.Type objectType, object existingValue, JsonSerializer serializer)
        {
            var token = Newtonsoft.Json.Linq.JToken.Load(reader);

            return token.Type switch
            {
                Newtonsoft.Json.Linq.JTokenType.Array => token.ToObject<List<KitsuResourceId>>(),
                Newtonsoft.Json.Linq.JTokenType.Object => new List<KitsuResourceId> { token.ToObject<KitsuResourceId>() },
                _ => new List<KitsuResourceId>()
            };
        }

        public override void WriteJson(JsonWriter writer, object value, JsonSerializer serializer)
        {
            throw new System.NotSupportedException();
        }
    }
}
