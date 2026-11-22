using NzbDrone.Core.Datastore;

namespace NzbDrone.Core.Tv
{
    public class AnimeTitle : IEmbeddedDocument
    {
        public string Title { get; set; }
        public string Language { get; set; }
        public AnimeTitleType Type { get; set; }
    }

    public enum AnimeTitleType
    {
        Main = 0,
        Official = 1,
        Synonym = 2,
        Short = 3,
        Card = 4,
        Kana = 5
    }
}
