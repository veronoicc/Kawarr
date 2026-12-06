using System.Collections.Generic;
using Moq;
using NUnit.Framework;
using NzbDrone.Core.DecisionEngine;
using NzbDrone.Core.Download;
using NzbDrone.Core.IndexerSearch;
using NzbDrone.Core.Queue;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.Test.IndexerSearchTests
{
    [TestFixture]
    public class EpisodeSearchServiceFixture : CoreTest<EpisodeSearchService>
    {
        [TestCase(SeriesStatusType.Ended, AniDbEpisodeType.Regular, 1)]
        [TestCase(SeriesStatusType.Ended, AniDbEpisodeType.Special, 0)]
        [TestCase(SeriesStatusType.Continuing, AniDbEpisodeType.Regular, 0)]
        public void should_search_undated_monitored_episode_only_for_ended_series_regular_episodes(SeriesStatusType status, AniDbEpisodeType type, int expected)
        {
            var series = new Series { Id = 1, Status = status };
            var episode = new Episode { Id = 5, SeriesId = series.Id, Monitored = true, EpisodeType = type };

            Mocker.GetMock<ISeriesService>().Setup(s => s.GetSeries(series.Id)).Returns(series);
            Mocker.GetMock<IEpisodeService>().Setup(s => s.GetEpisodeBySeries(series.Id)).Returns(new List<Episode> { episode });
            Mocker.GetMock<IQueueService>().Setup(s => s.GetQueue()).Returns(new List<Queue.Queue>());
            Mocker.GetMock<ISearchForReleases>().Setup(s => s.EpisodeSearch(episode, false, false)).ReturnsAsync(new List<DownloadDecision>());
            Mocker.GetMock<IProcessDownloadDecisions>()
                  .Setup(s => s.ProcessDecisions(It.IsAny<List<DownloadDecision>>()))
                  .ReturnsAsync(new ProcessedDecisions(new List<DownloadDecision>(), new List<DownloadDecision>(), new List<DownloadDecision>()));

            Subject.Execute(new MissingEpisodeSearchCommand { SeriesId = series.Id, Monitored = true });

            Mocker.GetMock<ISearchForReleases>().Verify(v => v.EpisodeSearch(episode, false, false), Times.Exactly(expected));
        }
    }
}
