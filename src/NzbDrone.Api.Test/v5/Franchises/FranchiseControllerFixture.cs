using System.Collections.Generic;
using System.Linq;
using FluentAssertions;
using Kawarr.Api.V5.Franchises;
using Moq;
using NUnit.Framework;
using NzbDrone.Core.Franchises;
using NzbDrone.Core.MetadataSource.AniDb;
using NzbDrone.Core.Profiles.Qualities;
using NzbDrone.Core.Tv;
using NzbDrone.Test.Common;

namespace NzbDrone.Api.Test.v5.Franchises
{
    [TestFixture]
    public class FranchiseControllerFixture : TestBase<FranchiseController>
    {
        private Franchise _franchise;

        [SetUp]
        public void Setup()
        {
            _franchise = new Franchise { Id = 1, Title = "Oreimo", RootAniDbId = 7525, QualityProfileId = 1 };

            Mocker.GetMock<IFranchiseService>().Setup(f => f.Get(1)).Returns(_franchise);

            Mocker.GetMock<ISeriesService>()
                  .Setup(s => s.FindByFranchiseId(1))
                  .Returns(new List<Series>
                  {
                      new Series { Id = 11, AniDbId = 9134, Title = "Season 2", Format = AnimeFormat.TvSeries },
                      new Series { Id = 10, AniDbId = 7525, Title = "Season 1", Format = AnimeFormat.TvSeries }
                  });

            Mocker.GetMock<IAnimeRelationRepository>()
                  .Setup(r => r.FindByAniDbId(7525))
                  .Returns(new List<AnimeRelation>
                  {
                      new AnimeRelation { AniDbId = 7525, RelatedAniDbId = 9134, RelationType = AnimeRelationType.Sequel },
                      new AnimeRelation { AniDbId = 7525, RelatedAniDbId = 11981, RelationType = AnimeRelationType.SameSetting }
                  });

            Mocker.GetMock<IAnimeRelationRepository>()
                  .Setup(r => r.FindByAniDbId(9134))
                  .Returns(new List<AnimeRelation>());

            Mocker.GetMock<IAniDbTitlesService>()
                  .Setup(t => t.GetTitles(11981))
                  .Returns(new List<AniDbTitle>
                  {
                      new AniDbTitle { AniDbId = 11981, Title = "Eromanga Sensei (syn)", Type = "syn" },
                      new AniDbTitle { AniDbId = 11981, Title = "Eromanga-sensei", Type = "main" }
                  });
        }

        [Test]
        public void should_list_entries_by_start_date_and_flag_library_relations()
        {
            var resource = Subject.Get(1).Value;

            resource.Entries.Select(e => e.AniDbId).Should().Equal(7525, 9134);

            var sequel = resource.Relations.Single(r => r.RelatedAniDbId == 9134);
            sequel.InLibrary.Should().BeTrue();
            sequel.SeriesId.Should().Be(11);
            sequel.RelatedTitle.Should().Be("Season 2");
        }

        [Test]
        public void should_use_anidb_titles_for_relations_not_in_library()
        {
            var related = Subject.Get(1).Value.Relations.Single(r => r.RelatedAniDbId == 11981);

            related.InLibrary.Should().BeFalse();
            related.SeriesId.Should().BeNull();
            related.RelatedTitle.Should().Be("Eromanga-sensei");
        }

        [Test]
        public void should_update_monitor_new_entries()
        {
            Mocker.GetMock<IQualityProfileService>().Setup(q => q.Exists(2)).Returns(true);
            Mocker.GetMock<IFranchiseService>().Setup(f => f.Update(It.IsAny<Franchise>())).Returns<Franchise>(f => f);

            var result = Subject.Update(1, new FranchiseResource
            {
                MonitorNewEntries = MonitorNewEntriesType.NewCoursOnly,
                QualityProfileId = 2,
                RootFolderPath = "/media",
                DefaultWatchOrderId = 3
            }).Value;

            result.MonitorNewEntries.Should().Be(MonitorNewEntriesType.NewCoursOnly);
            _franchise.QualityProfileId.Should().Be(2);
            _franchise.DefaultWatchOrderId.Should().Be(3);
            Mocker.GetMock<IFranchiseService>().Verify(f => f.Update(_franchise), Times.Once());
        }
    }
}
