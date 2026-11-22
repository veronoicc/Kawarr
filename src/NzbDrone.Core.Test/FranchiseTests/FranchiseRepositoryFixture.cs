using System.Linq;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Franchises;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.FranchiseTests
{
    [TestFixture]
    public class FranchiseRepositoryFixture : DbTest<FranchiseRepository, Franchise>
    {
        [Test]
        public void should_find_franchise_by_cleaned_title()
        {
            Subject.Insert(new Franchise { Title = "Ore no Imouto ga Konna ni Kawaii Wake ga Nai", RootAniDbId = 7525 });
            Subject.Insert(new Franchise { Title = "Another Franchise", RootAniDbId = 1 });

            var found = Subject.FindByCleanTitle("Ore no Imouto ga Konna ni Kawaii Wake ga Nai".CleanSeriesTitle());

            found.Should().HaveCount(1);
            found.First().RootAniDbId.Should().Be(7525);
        }
    }
}
