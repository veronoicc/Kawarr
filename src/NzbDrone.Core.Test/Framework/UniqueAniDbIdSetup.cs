using System.Threading;
using FizzWare.NBuilder;
using NUnit.Framework;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.Test
{
    // Series.AniDbId / Episodes.AniDbEpisodeId have full unique indexes. NBuilder's sequential naming restarts at 1
    // for every builder (and list builders ignore custom namers), so builders inserting several objects would
    // collide. Builders leave both at 0 and TestDatabase hands out process-wide unique ids on insert.
    [SetUpFixture]
    public class UniqueAniDbIdSetup
    {
        private static int _next = 1000;

        public static void AssignIfUnset(object item)
        {
            switch (item)
            {
                case Series { AniDbId: 0 } s:
                    s.AniDbId = Interlocked.Increment(ref _next);
                    break;
                case Episode { AniDbEpisodeId: 0 } e:
                    e.AniDbEpisodeId = Interlocked.Increment(ref _next);
                    break;
            }
        }

        [OneTimeSetUp]
        public void SetUp()
        {
            BuilderSetup.DisablePropertyNamingFor<Series, int>(s => s.AniDbId);
            BuilderSetup.DisablePropertyNamingFor<Episode, int>(e => e.AniDbEpisodeId);
        }
    }
}
