using FizzWare.NBuilder;
using NUnit.Framework;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.Test
{
    // Series.AniDbId / Episodes.AniDbEpisodeId have unique indexes (for ids > 0); NBuilder's sequential naming
    // restarts at 1 for every builder, so builders that insert several objects would collide. Keep them at 0.
    [SetUpFixture]
    public class UniqueAniDbIdSetup
    {
        [OneTimeSetUp]
        public void SetUp()
        {
            BuilderSetup.DisablePropertyNamingFor<Series, int>(s => s.AniDbId);
            BuilderSetup.DisablePropertyNamingFor<Episode, int>(e => e.AniDbEpisodeId);
        }
    }
}
