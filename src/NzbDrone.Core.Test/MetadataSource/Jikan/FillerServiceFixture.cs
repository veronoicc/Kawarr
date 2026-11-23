using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Serializer;
using NzbDrone.Core.MetadataSource.Jikan;
using NzbDrone.Core.MetadataSource.Mappings;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Core.Tv;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.MetadataSource.Jikan
{
    [TestFixture]
    public class FillerServiceFixture : CoreTest<FillerService>
    {
        private Series _series;
        private List<Episode> _episodes;

        [SetUp]
        public void Setup()
        {
            _series = new Series { Id = 1, AniDbId = 100, MalIds = new HashSet<int> { 21 } };
            _episodes = Enumerable.Range(1, 4)
                                  .Select(n => new Episode { Id = n, SeriesId = 1, EpisodeType = AniDbEpisodeType.Regular, EpisodeNumber = n })
                                  .ToList();

            Mocker.GetMock<ISeriesService>().Setup(s => s.GetAllSeries()).Returns(new List<Series> { _series });
            Mocker.GetMock<IEpisodeService>().Setup(s => s.GetEpisodeBySeries(1)).Returns(_episodes);
        }

        private JikanEpisodePage Fixture()
        {
            return JsonSerializer.Deserialize<JikanEpisodePage>(ReadAllText("Files/Jikan/episodes-21-page1.json"), STJson.GetSerializerSettings());
        }

        [Test]
        public void should_set_flags_by_episode_number()
        {
            Mocker.GetMock<IJikanClient>().Setup(c => c.GetEpisodes(21, 1)).Returns(Fixture());

            Subject.Execute(new RefreshFillerDataCommand());

            _episodes.Select(e => e.IsFiller).Should().Equal(false, true, false, false);
            _episodes.Select(e => e.IsRecap).Should().Equal(false, false, true, false);
            Mocker.GetMock<IEpisodeService>().Verify(s => s.UpdateFlags(It.Is<List<Episode>>(l => l.Select(e => e.Id).SequenceEqual(new[] { 2, 3 }))), Times.Once());
            Mocker.GetMock<IEpisodeMonitoredService>().Verify(s => s.UnmonitorSkipped(_series, It.IsAny<IEnumerable<Episode>>()), Times.Once());
            Subject.LastUpdateError.Should().BeNull();
        }

        [Test]
        public void should_follow_pagination()
        {
            var page1 = new JikanEpisodePage
            {
                Pagination = new JikanPagination { HasNextPage = true },
                Data = new List<JikanEpisode> { new JikanEpisode { MalId = 1 } }
            };

            var page2 = new JikanEpisodePage
            {
                Pagination = new JikanPagination { HasNextPage = false },
                Data = new List<JikanEpisode> { new JikanEpisode { MalId = 2, Filler = true } }
            };

            Mocker.GetMock<IJikanClient>().Setup(c => c.GetEpisodes(21, 1)).Returns(page1);
            Mocker.GetMock<IJikanClient>().Setup(c => c.GetEpisodes(21, 2)).Returns(page2);

            Subject.Execute(new RefreshFillerDataCommand());

            _episodes[1].IsFiller.Should().BeTrue();
            Mocker.GetMock<IJikanClient>().Verify(c => c.GetEpisodes(21, 3), Times.Never());
        }

        [Test]
        public void should_leave_flags_when_jikan_fails()
        {
            _episodes[0].IsFiller = true;
            Mocker.GetMock<IJikanClient>().Setup(c => c.GetEpisodes(21, 1)).Throws(new JikanException("down"));

            Subject.Execute(new RefreshFillerDataCommand());

            _episodes[0].IsFiller.Should().BeTrue();
            Mocker.GetMock<IEpisodeService>().Verify(s => s.UpdateFlags(It.IsAny<List<Episode>>()), Times.Never());
            Subject.LastUpdateError.Should().Be("down");
            ExceptionVerification.ExpectedWarns(1);
        }

        [Test]
        public void should_isolate_failures_per_entry()
        {
            var other = new Series { Id = 2, AniDbId = 200, MalIds = new HashSet<int> { 5 } };
            Mocker.GetMock<ISeriesService>().Setup(s => s.GetAllSeries()).Returns(new List<Series> { other, _series });
            Mocker.GetMock<IJikanClient>().Setup(c => c.GetEpisodes(5, 1)).Throws(new JikanException("boom"));
            Mocker.GetMock<IJikanClient>().Setup(c => c.GetEpisodes(21, 1)).Returns(Fixture());

            Subject.Execute(new RefreshFillerDataCommand());

            _episodes[1].IsFiller.Should().BeTrue();
            ExceptionVerification.ExpectedWarns(1);
        }

        [Test]
        public void should_use_mapping_mal_id_when_series_has_none()
        {
            _series.MalIds.Clear();
            Mocker.GetMock<IAnimeMappingService>().Setup(m => m.FindByAniDbId(100)).Returns(new AnimeIdMapping { AniDbId = 100, MalId = 21 });
            Mocker.GetMock<IJikanClient>().Setup(c => c.GetEpisodes(21, 1)).Returns(Fixture());

            Subject.Execute(new RefreshFillerDataCommand());

            _episodes[1].IsFiller.Should().BeTrue();
        }

        [Test]
        public void should_skip_entries_without_mal_id()
        {
            _series.MalIds.Clear();

            Subject.Execute(new RefreshFillerDataCommand());

            Mocker.GetMock<IJikanClient>().Verify(c => c.GetEpisodes(It.IsAny<int>(), It.IsAny<int>()), Times.Never());
        }

        [Test]
        public void should_leave_flags_when_fields_absent()
        {
            _episodes[0].IsFiller = true;
            var page = new JikanEpisodePage
            {
                Pagination = new JikanPagination { HasNextPage = false },
                Data = new List<JikanEpisode> { new JikanEpisode { MalId = 1 }, new JikanEpisode { MalId = 2 } }
            };

            Mocker.GetMock<IJikanClient>().Setup(c => c.GetEpisodes(21, 1)).Returns(page);

            Subject.Execute(new RefreshFillerDataCommand());

            _episodes[0].IsFiller.Should().BeTrue();
            Mocker.GetMock<IEpisodeService>().Verify(s => s.UpdateFlags(It.IsAny<List<Episode>>()), Times.Never());
            Subject.LastUpdateError.Should().NotBeNull();
            ExceptionVerification.ExpectedWarns(1);
        }

        [Test]
        public void should_skip_null_flags_on_individual_episodes()
        {
            _episodes[0].IsFiller = true;
            var page = new JikanEpisodePage
            {
                Pagination = new JikanPagination { HasNextPage = false },
                Data = new List<JikanEpisode> { new JikanEpisode { MalId = 1 }, new JikanEpisode { MalId = 2, Filler = true } }
            };

            Mocker.GetMock<IJikanClient>().Setup(c => c.GetEpisodes(21, 1)).Returns(page);

            Subject.Execute(new RefreshFillerDataCommand());

            _episodes[0].IsFiller.Should().BeTrue();
            _episodes[1].IsFiller.Should().BeTrue();
            Subject.LastUpdateError.Should().BeNull();
        }

        [Test]
        public void should_stop_paginating_at_50_pages()
        {
            Mocker.GetMock<IJikanClient>().Setup(c => c.GetEpisodes(21, It.IsAny<int>())).Returns(new JikanEpisodePage
            {
                Pagination = new JikanPagination { HasNextPage = true },
                Data = new List<JikanEpisode> { new JikanEpisode { MalId = 1, Filler = false } }
            });

            Subject.Execute(new RefreshFillerDataCommand());

            Mocker.GetMock<IJikanClient>().Verify(c => c.GetEpisodes(21, It.IsAny<int>()), Times.Exactly(50));
        }
    }
}
