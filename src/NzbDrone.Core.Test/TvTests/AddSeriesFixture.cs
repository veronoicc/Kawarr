using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FizzWare.NBuilder;
using FluentAssertions;
using FluentValidation;
using FluentValidation.Results;
using Moq;
using NUnit.Framework;
using NzbDrone.Core.Exceptions;
using NzbDrone.Core.Franchises;
using NzbDrone.Core.Languages;
using NzbDrone.Core.MetadataSource;
using NzbDrone.Core.Organizer;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Core.Tv;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.TvTests
{
    [TestFixture]
    public class AddSeriesFixture : CoreTest<AddSeriesService>
    {
        private Series _fakeSeries;

        [SetUp]
        public void Setup()
        {
            _fakeSeries = Builder<Series>
                .CreateNew()
                .With(s => s.Path = null)
                .With(s => s.AniDbId = 9541)
                .Build();

            Mocker.GetMock<ISeriesService>()
                  .Setup(s => s.AllSeriesAniDbIds())
                  .Returns(new Dictionary<int, int>());
        }

        private void GivenValidSeries(int aniDbId)
        {
            Mocker.GetMock<IProvideSeriesInfo>()
                  .Setup(s => s.GetSeriesInfo(aniDbId))
                  .Returns(new Tuple<Series, List<Episode>>(_fakeSeries, new List<Episode>()));
        }

        private void GivenValidPath()
        {
            Mocker.GetMock<IBuildFileNames>()
                  .Setup(s => s.GetSeriesPath(It.IsAny<Series>(), null))
                  .Returns<Series, NamingConfig>((c, n) => Path.Combine(c.RootFolderPath, c.Title));

            Mocker.GetMock<IAddSeriesValidator>()
                  .Setup(s => s.Validate(It.IsAny<Series>()))
                  .Returns(new ValidationResult());
        }

        [Test]
        public void should_be_able_to_add_a_series_without_passing_in_title()
        {
            var newSeries = new Series
            {
                AniDbId = 9541,
                RootFolderPath = @"C:\Test\TV",
                Language = Language.English
            };

            GivenValidSeries(newSeries.AniDbId);
            GivenValidPath();

            var series = Subject.AddSeries(newSeries);

            series.Title.Should().Be(_fakeSeries.Title);
        }

        [Test]
        public void should_have_proper_path()
        {
            var newSeries = new Series
                            {
                                AniDbId = 9541,
                                RootFolderPath = @"C:\Test\TV",
                                Language = Language.English
                            };

            GivenValidSeries(newSeries.AniDbId);
            GivenValidPath();

            var series = Subject.AddSeries(newSeries);

            series.Path.Should().Be(Path.Combine(newSeries.RootFolderPath, _fakeSeries.Title));
        }

        [Test]
        public void should_throw_if_series_validation_fails()
        {
            var newSeries = new Series
            {
                AniDbId = 9541,
                Path = @"C:\Test\TV\Title1",
                Language = Language.English
            };

            GivenValidSeries(newSeries.AniDbId);

            Mocker.GetMock<IAddSeriesValidator>()
                  .Setup(s => s.Validate(It.IsAny<Series>()))
                  .Returns(new ValidationResult(new List<ValidationFailure>
                                                {
                                                    new ValidationFailure("Path", "Test validation failure")
                                                }));

            Assert.Throws<ValidationException>(() => Subject.AddSeries(newSeries));
        }

        [Test]
        public void should_throw_if_series_cannot_be_found()
        {
            var newSeries = new Series
            {
                AniDbId = 9541,
                Path = @"C:\Test\TV\Title1",
                Language = Language.English
            };

            Mocker.GetMock<IProvideSeriesInfo>()
                  .Setup(s => s.GetSeriesInfo(newSeries.AniDbId))
                  .Throws(new SeriesNotFoundException(newSeries.AniDbId));

            Mocker.GetMock<IAddSeriesValidator>()
                  .Setup(s => s.Validate(It.IsAny<Series>()))
                  .Returns(new ValidationResult(new List<ValidationFailure>
                                                {
                                                    new ValidationFailure("Path", "Test validation failure")
                                                }));

            Assert.Throws<ValidationException>(() => Subject.AddSeries(newSeries));

            ExceptionVerification.ExpectedErrors(1);
        }

        [Test]
        public void should_fetch_series_info_by_anidb_id()
        {
            var newSeries = new Series
            {
                AniDbId = 9541,
                RootFolderPath = @"C:\Test\TV",
                Language = Language.Spanish
            };

            GivenValidSeries(newSeries.AniDbId);
            GivenValidPath();

            var series = Subject.AddSeries(newSeries);

            series.Language.Should().Be(Language.Spanish);

            Mocker.GetMock<IProvideSeriesInfo>()
                  .Verify(s => s.GetSeriesInfo(9541), Times.Once());
        }

        [Test]
        public void should_keep_tvdb_id_from_metadata()
        {
            var newSeries = new Series { AniDbId = 9541, TvdbId = 0, RootFolderPath = @"C:\Test\TV" };
            _fakeSeries.TvdbId = 133391;

            GivenValidSeries(9541);
            GivenValidPath();

            Subject.AddSeries(newSeries).TvdbId.Should().Be(133391);
        }

        [Test]
        public void should_assign_franchise_before_inserting()
        {
            var newSeries = new Series { AniDbId = 9541, RootFolderPath = @"C:\Test\TV" };

            GivenValidSeries(9541);
            GivenValidPath();

            Mocker.GetMock<IFranchiseService>()
                  .Setup(f => f.GetOrCreateForSeries(It.IsAny<Series>()))
                  .Callback<Series>(s => s.FranchiseId = 42)
                  .Returns(new Franchise { Id = 42 });

            Mocker.GetMock<ISeriesService>()
                  .Setup(s => s.AddSeries(It.IsAny<Series>()))
                  .Callback<Series>(s => s.FranchiseId.Should().Be(42))
                  .Returns<Series>(s => s);

            Subject.AddSeries(newSeries);

            Mocker.GetMock<ISeriesService>().Verify(s => s.AddSeries(It.IsAny<Series>()), Times.Once());
        }

        [Test]
        public void should_add_remaining_franchise_entries_when_requested()
        {
            var newSeries = new Series
            {
                AniDbId = 9541,
                RootFolderPath = @"C:\Test\TV",
                QualityProfileId = 4,
                Monitored = true,
                Tags = new HashSet<int> { 3 },
                AddOptions = new AddSeriesOptions { Monitor = MonitorTypes.Future, AddFranchise = true, SearchForMissingEpisodes = true }
            };

            GivenValidPath();

            Mocker.GetMock<IProvideSeriesInfo>()
                  .Setup(s => s.GetSeriesInfo(It.IsAny<int>()))
                  .Returns<int>(id => new Tuple<Series, List<Episode>>(new Series { AniDbId = id, Title = $"Title {id}" }, new List<Episode>()));

            Mocker.GetMock<IFranchiseService>()
                  .Setup(f => f.GetMemberAniDbIds(9541))
                  .Returns(new List<int> { 9541, 10944, 11803 });

            Mocker.GetMock<ISeriesService>()
                  .Setup(s => s.AllSeriesAniDbIds())
                  .Returns(new Dictionary<int, int> { { 5, 11803 } });

            List<Series> added = null;

            Mocker.GetMock<ISeriesService>()
                  .Setup(s => s.AddSeries(It.IsAny<List<Series>>()))
                  .Callback<List<Series>>(l => added = l)
                  .Returns<List<Series>>(l => l);

            Subject.AddSeries(newSeries);

            added.Should().ContainSingle();
            added[0].AniDbId.Should().Be(10944);
            added[0].QualityProfileId.Should().Be(4);
            added[0].RootFolderPath.Should().Be(@"C:\Test\TV");
            added[0].Tags.Should().BeEquivalentTo(new[] { 3 });
            added[0].AddOptions.Monitor.Should().Be(MonitorTypes.Future);
            added[0].AddOptions.AddFranchise.Should().BeFalse();
            added[0].AddOptions.SearchForMissingEpisodes.Should().BeFalse();
        }

        [Test]
        public void should_add_remaining_franchise_entries_when_tags_were_omitted()
        {
            var newSeries = new Series
            {
                AniDbId = 9541,
                RootFolderPath = @"C:\Test\TV",
                QualityProfileId = 4,
                Monitored = true,
                Tags = null,
                AddOptions = new AddSeriesOptions { Monitor = MonitorTypes.All, AddFranchise = true }
            };

            GivenValidPath();

            Mocker.GetMock<IProvideSeriesInfo>()
                  .Setup(s => s.GetSeriesInfo(It.IsAny<int>()))
                  .Returns<int>(id => new Tuple<Series, List<Episode>>(new Series { AniDbId = id, Title = $"Title {id}", Tags = null }, new List<Episode>()));

            Mocker.GetMock<IFranchiseService>()
                  .Setup(f => f.GetMemberAniDbIds(9541))
                  .Returns(new List<int> { 9541, 10944 });

            Mocker.GetMock<ISeriesService>()
                  .Setup(s => s.AllSeriesAniDbIds())
                  .Returns(new Dictionary<int, int>());

            List<Series> added = null;

            Mocker.GetMock<ISeriesService>()
                  .Setup(s => s.AddSeries(It.IsAny<List<Series>>()))
                  .Callback<List<Series>>(l => added = l)
                  .Returns<List<Series>>(l => l);

            Subject.AddSeries(newSeries);

            added.Should().ContainSingle().Which.AniDbId.Should().Be(10944);
        }

        [Test]
        public void should_add_remaining_franchise_entries_for_bulk_adds_when_requested()
        {
            var newSeries = new Series
            {
                AniDbId = 9541,
                RootFolderPath = @"C:\Test\TV",
                QualityProfileId = 4,
                Monitored = true,
                AddOptions = new AddSeriesOptions { Monitor = MonitorTypes.All, AddFranchise = true }
            };

            GivenValidPath();

            Mocker.GetMock<IProvideSeriesInfo>()
                  .Setup(s => s.GetSeriesInfo(It.IsAny<int>()))
                  .Returns<int>(id => new Tuple<Series, List<Episode>>(new Series { AniDbId = id, Title = $"Title {id}" }, new List<Episode>()));

            Mocker.GetMock<IFranchiseService>()
                  .Setup(f => f.GetMemberAniDbIds(9541))
                  .Returns(new List<int> { 9541, 10944 });

            var calls = new List<List<Series>>();

            Mocker.GetMock<ISeriesService>()
                  .Setup(s => s.AddSeries(It.IsAny<List<Series>>()))
                  .Callback<List<Series>>(l => calls.Add(l.ToList()))
                  .Returns<List<Series>>(l => l);

            Subject.AddSeries(new List<Series> { newSeries }, true);

            calls.Should().HaveCount(2);
            calls[1].Should().ContainSingle().Which.AniDbId.Should().Be(10944);
        }

        [Test]
        public void should_not_add_skipped_franchise_entries_for_bulk_adds()
        {
            var newSeries = new Series
            {
                AniDbId = 9541,
                RootFolderPath = @"C:\Test\TV",
                QualityProfileId = 4,
                Monitored = true,
                AddOptions = new AddSeriesOptions { Monitor = MonitorTypes.All, AddFranchise = true }
            };

            GivenValidPath();

            Mocker.GetMock<IProvideSeriesInfo>()
                  .Setup(s => s.GetSeriesInfo(It.IsAny<int>()))
                  .Returns<int>(id => new Tuple<Series, List<Episode>>(new Series { AniDbId = id, Title = $"Title {id}" }, new List<Episode>()));

            Mocker.GetMock<IFranchiseService>()
                  .Setup(f => f.GetMemberAniDbIds(9541))
                  .Returns(new List<int> { 9541, 10944 });

            Mocker.GetMock<ISeriesService>()
                  .Setup(s => s.AddSeries(It.IsAny<List<Series>>()))
                  .Returns<List<Series>>(l => l);

            Subject.AddSeries(new List<Series> { newSeries }, true, new HashSet<int> { 10944 });

            Mocker.GetMock<ISeriesService>().Verify(s => s.AddSeries(It.IsAny<List<Series>>()), Times.Once());
        }

        [Test]
        public void should_not_add_franchise_entries_by_default()
        {
            var newSeries = new Series { AniDbId = 9541, RootFolderPath = @"C:\Test\TV", AddOptions = new AddSeriesOptions { Monitor = MonitorTypes.All } };

            GivenValidSeries(9541);
            GivenValidPath();

            Subject.AddSeries(newSeries);

            Mocker.GetMock<IFranchiseService>().Verify(f => f.GetMemberAniDbIds(It.IsAny<int>()), Times.Never());
        }

        [Test]
        public void should_skip_entries_already_in_the_library_when_adding_a_list()
        {
            GivenValidPath();

            Mocker.GetMock<IProvideSeriesInfo>()
                  .Setup(s => s.GetSeriesInfo(It.IsAny<int>()))
                  .Returns<int>(id => new Tuple<Series, List<Episode>>(new Series { AniDbId = id, Title = $"Title {id}" }, new List<Episode>()));

            Mocker.GetMock<ISeriesService>()
                  .Setup(s => s.AllSeriesAniDbIds())
                  .Returns(new Dictionary<int, int> { { 1, 9541 } });

            Mocker.GetMock<ISeriesService>()
                  .Setup(s => s.AddSeries(It.IsAny<List<Series>>()))
                  .Returns<List<Series>>(l => l);

            var result = Subject.AddSeries(new List<Series>
            {
                new Series { AniDbId = 9541, RootFolderPath = @"C:\Test\TV" },
                new Series { AniDbId = 10944, RootFolderPath = @"C:\Test\TV" },
                new Series { AniDbId = 10944, RootFolderPath = @"C:\Test\TV" }
            });

            result.Select(s => s.AniDbId).Should().Equal(10944);
        }

        [Test]
        public void should_throw_without_fetching_metadata_for_missing_anidb_id()
        {
            var newSeries = new Series { AniDbId = 0, RootFolderPath = @"C:\Test\TV" };

            Assert.Throws<ValidationException>(() => Subject.AddSeries(newSeries));

            Mocker.GetMock<IProvideSeriesInfo>().Verify(s => s.GetSeriesInfo(It.IsAny<int>()), Times.Never());
        }

        [Test]
        public void should_skip_list_items_without_anidb_id_without_fetching_metadata()
        {
            GivenValidPath();

            Mocker.GetMock<ISeriesService>()
                  .Setup(s => s.AddSeries(It.IsAny<List<Series>>()))
                  .Returns<List<Series>>(l => l);

            var result = Subject.AddSeries(new List<Series>
            {
                new Series { AniDbId = 0, RootFolderPath = @"C:\Test\TV" },
                new Series { AniDbId = -1, RootFolderPath = @"C:\Test\TV" }
            });

            result.Should().BeEmpty();
            Mocker.GetMock<IProvideSeriesInfo>().Verify(s => s.GetSeriesInfo(It.IsAny<int>()), Times.Never());
        }

        [Test]
        public void should_re_resolve_franchise_before_batch_insert_after_a_merge()
        {
            GivenValidPath();

            Mocker.GetMock<IProvideSeriesInfo>()
                  .Setup(s => s.GetSeriesInfo(It.IsAny<int>()))
                  .Returns<int>(id => new Tuple<Series, List<Episode>>(new Series { AniDbId = id, Title = $"Title {id}" }, new List<Episode>()));

            // First resolution returns a franchise that a later merge deletes (99); re-resolving yields the survivor (1).
            var calls = new Dictionary<int, int>();

            Mocker.GetMock<IFranchiseService>()
                  .Setup(f => f.GetOrCreateForSeries(It.IsAny<Series>()))
                  .Callback<Series>(s =>
                  {
                      calls[s.AniDbId] = calls.GetValueOrDefault(s.AniDbId) + 1;
                      s.FranchiseId = calls[s.AniDbId] == 1 ? 99 : 1;
                  })
                  .Returns(new Franchise { Id = 1 });

            List<Series> inserted = null;

            Mocker.GetMock<ISeriesService>()
                  .Setup(s => s.AddSeries(It.IsAny<List<Series>>()))
                  .Callback<List<Series>>(l => inserted = l)
                  .Returns<List<Series>>(l => l);

            Subject.AddSeries(new List<Series>
            {
                new Series { AniDbId = 9541, RootFolderPath = @"C:\Test\TV" },
                new Series { AniDbId = 10944, RootFolderPath = @"C:\Test\TV" }
            });

            inserted.Should().HaveCount(2);
            inserted.Should().OnlyContain(s => s.FranchiseId == 1);
        }

        [Test]
        public void should_not_fail_the_add_when_remaining_franchise_entries_fail()
        {
            var newSeries = new Series
            {
                AniDbId = 9541,
                RootFolderPath = @"C:\Test\TV",
                AddOptions = new AddSeriesOptions { Monitor = MonitorTypes.All, AddFranchise = true }
            };

            GivenValidSeries(9541);
            GivenValidPath();

            Mocker.GetMock<IFranchiseService>()
                  .Setup(f => f.GetMemberAniDbIds(9541))
                  .Throws(new TimeoutException());

            Subject.AddSeries(newSeries).AniDbId.Should().Be(9541);

            Mocker.GetMock<ISeriesService>().Verify(s => s.AddSeries(It.IsAny<Series>()), Times.Once());
            ExceptionVerification.ExpectedWarns(1);
        }
    }
}
