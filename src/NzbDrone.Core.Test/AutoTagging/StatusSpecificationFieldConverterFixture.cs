using System.Linq;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.AutoTagging.Specifications;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.Test.AutoTagging
{
    [TestFixture]
    public class StatusSpecificationFieldConverterFixture : CoreTest
    {
        [Test]
        public void should_not_offer_unknown_status()
        {
            var options = new StatusSpecificationFieldConverter().GetSelectOptions();

            options.Select(o => o.Value).Should().NotContain((int)SeriesStatusType.Unknown);
        }

        [Test]
        public void should_offer_library_statuses()
        {
            var options = new StatusSpecificationFieldConverter().GetSelectOptions();

            options.Select(o => o.Value).Should().BeEquivalentTo(new[]
            {
                (int)SeriesStatusType.Deleted,
                (int)SeriesStatusType.Continuing,
                (int)SeriesStatusType.Ended,
                (int)SeriesStatusType.Upcoming
            });
        }
    }
}
