using System;
using System.Collections.Generic;
using System.Linq;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Core.Franchises;
using NzbDrone.Core.MetadataSource.AniDb;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Core.Tv;
using NzbDrone.Core.Tv.Events;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.Franchises
{
    [TestFixture]
    public class FranchiseAutoAddServiceFixture : CoreTest<FranchiseAutoAddService>
    {
        private const int Source = 100;
        private const int Target = 200;

        private Franchise _franchise;
        private Series _entry;
        private List<Series> _added;

        [SetUp]
        public void Setup()
        {
            _added = new List<Series>();

            _franchise = new Franchise
            {
                Id = 1,
                MonitorNewEntries = MonitorNewEntriesType.NewCoursOnly,
                QualityProfileId = 7,
                RootFolderPath = "/media",
                Tags = new HashSet<int> { 3 }
            };

            _entry = new Series
            {
                Id = 10,
                AniDbId = Source,
                FranchiseId = 1,
                FirstAired = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc),
                Tags = new HashSet<int>()
            };

            Mocker.GetMock<IFranchiseService>().Setup(f => f.Get(1)).Returns(() => _franchise);
            Mocker.GetMock<ISeriesService>().Setup(s => s.FindByFranchiseId(1)).Returns(() => new List<Series> { _entry });
            Mocker.GetMock<ISeriesService>().Setup(s => s.AllSeriesAniDbIds()).Returns(() => new Dictionary<int, int> { { _entry.Id, _entry.AniDbId } });
            Mocker.GetMock<IAnimeRelationRepository>().Setup(r => r.FindByAniDbId(It.IsAny<int>())).Returns(new List<AnimeRelation>());

            Mocker.GetMock<IAddSeriesService>()
                  .Setup(a => a.AddSeries(It.IsAny<Series>()))
                  .Returns<Series>(s =>
                  {
                      _added.Add(s);
                      return s;
                  });
        }

        private void GivenRelation(AnimeRelationType type, string targetType, string start)
        {
            Mocker.GetMock<IAnimeRelationRepository>()
                  .Setup(r => r.FindByAniDbId(Source))
                  .Returns(new List<AnimeRelation> { new AnimeRelation { AniDbId = Source, RelatedAniDbId = Target, RelationType = type } });

            var xml = $"<anime id=\"{Target}\" restricted=\"false\"><type>{targetType}</type>{(start == null ? string.Empty : $"<startdate>{start}</startdate>")}" +
                      "<titles><title xml:lang=\"x-jat\" type=\"main\">Target</title></titles></anime>";

            Mocker.GetMock<IAniDbCacheRepository>()
                  .Setup(c => c.FindByAniDbId(Target))
                  .Returns(AniDbCache.Create(Target, xml, DateTime.UtcNow));
        }

        private void WhenUpdated()
        {
            Subject.HandleAsync(new SeriesUpdatedEvent(_entry));
        }

        [Test]
        public void should_add_new_sequel_for_new_cours_only()
        {
            GivenRelation(AnimeRelationType.Sequel, "TV Series", "2099-04-01");

            WhenUpdated();

            var added = _added.Should().ContainSingle().Which;
            added.AniDbId.Should().Be(Target);
            added.QualityProfileId.Should().Be(7);
            added.RootFolderPath.Should().Be("/media");
            added.Tags.Should().BeEquivalentTo(new[] { 3 });
            added.Monitored.Should().BeTrue();
            added.AddOptions.Monitor.Should().Be(MonitorTypes.All);
        }

        [Test]
        public void should_not_add_old_sequel_for_new_cours_only()
        {
            GivenRelation(AnimeRelationType.Sequel, "TV Series", "2019-04-01");

            WhenUpdated();

            _added.Should().BeEmpty();
        }

        [Test]
        public void should_add_movie_for_main_story()
        {
            _franchise.MonitorNewEntries = MonitorNewEntriesType.MainStory;
            GivenRelation(AnimeRelationType.SideStory, "Movie", "2019-04-01");

            WhenUpdated();

            _added.Should().ContainSingle().Which.AniDbId.Should().Be(Target);
        }

        [Test]
        public void should_not_add_ova_side_story_for_main_story()
        {
            _franchise.MonitorNewEntries = MonitorNewEntriesType.MainStory;
            GivenRelation(AnimeRelationType.SideStory, "OVA", "2021-04-01");

            WhenUpdated();

            _added.Should().BeEmpty();
        }

        [Test]
        public void should_add_side_story_for_everything()
        {
            _franchise.MonitorNewEntries = MonitorNewEntriesType.Everything;
            GivenRelation(AnimeRelationType.SideStory, "OVA", "2019-04-01");

            WhenUpdated();

            _added.Should().ContainSingle().Which.AniDbId.Should().Be(Target);
        }

        [Test]
        public void should_do_nothing_for_none()
        {
            _franchise.MonitorNewEntries = MonitorNewEntriesType.None;
            GivenRelation(AnimeRelationType.Sequel, "TV Series", "2021-04-01");

            WhenUpdated();

            _added.Should().BeEmpty();
        }

        [Test]
        public void should_skip_targets_already_in_library()
        {
            GivenRelation(AnimeRelationType.Sequel, "TV Series", "2021-04-01");
            Mocker.GetMock<ISeriesService>().Setup(s => s.AllSeriesAniDbIds()).Returns(new Dictionary<int, int> { { 10, Source }, { 11, Target } });

            WhenUpdated();

            _added.Should().BeEmpty();
        }

        [Test]
        public void should_skip_targets_without_cached_anidb_data()
        {
            GivenRelation(AnimeRelationType.Sequel, "TV Series", "2021-04-01");
            Mocker.GetMock<IAniDbCacheRepository>().Setup(c => c.FindByAniDbId(Target)).Returns((AniDbCache)null);

            WhenUpdated();

            _added.Should().BeEmpty();
        }

        [Test]
        public void should_add_sequel_with_unknown_start_date_and_monitor_all()
        {
            GivenRelation(AnimeRelationType.Sequel, "TV Series", null);

            WhenUpdated();

            _added.Should().ContainSingle().Which.AddOptions.Monitor.Should().Be(MonitorTypes.All);
        }

        [Test]
        public void should_monitor_future_for_aired_entries()
        {
            _franchise.MonitorNewEntries = MonitorNewEntriesType.Everything;
            GivenRelation(AnimeRelationType.SideStory, "OVA", "2019-04-01");

            WhenUpdated();

            _added.Single().AddOptions.Monitor.Should().Be(MonitorTypes.Future);
        }

        [Test]
        public void should_add_nothing_when_entry_has_no_franchise()
        {
            _entry.FranchiseId = 0;
            GivenRelation(AnimeRelationType.Sequel, "TV Series", "2021-04-01");

            WhenUpdated();

            _added.Should().BeEmpty();
        }

        [Test]
        public void should_continue_when_adding_one_target_fails()
        {
            _franchise.MonitorNewEntries = MonitorNewEntriesType.Everything;
            Mocker.GetMock<IAnimeRelationRepository>()
                  .Setup(r => r.FindByAniDbId(Source))
                  .Returns(new List<AnimeRelation>
                  {
                      new AnimeRelation { AniDbId = Source, RelatedAniDbId = 201, RelationType = AnimeRelationType.Sequel },
                      new AnimeRelation { AniDbId = Source, RelatedAniDbId = 202, RelationType = AnimeRelationType.Sequel }
                  });

            foreach (var aid in new[] { 201, 202 })
            {
                var xml = $"<anime id=\"{aid}\" restricted=\"false\"><type>TV Series</type><startdate>2021-01-01</startdate><titles><title xml:lang=\"x-jat\" type=\"main\">T</title></titles></anime>";
                Mocker.GetMock<IAniDbCacheRepository>().Setup(c => c.FindByAniDbId(aid)).Returns(AniDbCache.Create(aid, xml, DateTime.UtcNow));
            }

            Mocker.GetMock<IAddSeriesService>()
                  .Setup(a => a.AddSeries(It.Is<Series>(s => s.AniDbId == 201)))
                  .Throws(new Exception("boom"));

            WhenUpdated();

            _added.Should().ContainSingle().Which.AniDbId.Should().Be(202);
            ExceptionVerification.ExpectedWarns(1);
        }
    }
}
