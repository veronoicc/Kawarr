namespace Sonarr.Api.V3.Series
{
    public class AlternateTitleResource
    {
        public string Title { get; set; }
        public int? SeasonNumber => null;
        public int? SceneSeasonNumber => null;
        public string SceneOrigin => null;
        public string Comment => null;
    }
}
