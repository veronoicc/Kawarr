using System;
using System.Collections.Generic;
using System.Linq;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Core.ImportLists;
using NzbDrone.Core.ImportLists.ImportListItems;
using NzbDrone.Core.IndexerSearch;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.Messaging.Commands;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.Test.ImportListTests
{
    [TestFixture]
    public class ImportListWatchedServiceFixture : CoreTest<ImportListWatchedService>
    {
        private const int AniDbId = 9541;
        private const int AniListId = 16498;

        private Series _series;
        private List<Episode> _episodes;
        private List<EpisodeFile> _files;
        private List<ImportListDefinition> _lists;
        private List<ImportListItemInfo> _items;
        private List<List<Episode>> _watchedAtUpdates;

        [SetUp]
        public void Setup()
        {
            _series = new Series
            {
                Id = 1,
                AniDbId = AniDbId,
                AniListIds = new HashSet<int> { AniListId },
                MalIds = new HashSet<int>(),
                Monitored = true
            };

            _episodes = Enumerable.Range(1, 24)
                .Select(n => new Episode
                {
                    Id = n,
                    SeriesId = 1,
                    EpisodeNumber = n,
                    SeasonNumber = 1,
                    EpisodeType = AniDbEpisodeType.Regular,
                    Monitored = true,
                    EpisodeFileId = n
                })
                .ToList();

            _files = Enumerable.Range(1, 24)
                .Select(n => new EpisodeFile { Id = n, SeriesId = 1, RelativePath = $"ep{n}.mkv" })
                .ToList();

            _lists = new List<ImportListDefinition>();
            _items = new List<ImportListItemInfo>();
            _watchedAtUpdates = new List<List<Episode>>();

            Mocker.GetMock<IImportListFactory>().Setup(f => f.All()).Returns(() => _lists);
            Mocker.GetMock<IImportListStatusService>()
                .Setup(s => s.GetListStatus(It.IsAny<int>()))
                .Returns(new ImportListStatus { LastInfoSync = DateTime.UtcNow });
            Mocker.GetMock<IImportListItemService>().Setup(s => s.GetAllForLists(It.IsAny<List<int>>())).Returns(() => _items);
            Mocker.GetMock<ISeriesService>().Setup(s => s.GetAllSeries()).Returns(() => new List<Series> { _series });
            Mocker.GetMock<IEpisodeService>().Setup(s => s.GetEpisodesBySeries(It.IsAny<List<int>>())).Returns(() => _episodes);
            Mocker.GetMock<IEpisodeService>()
                .Setup(s => s.UpdateWatchedAt(It.IsAny<List<Episode>>()))
                .Callback<List<Episode>>(e => _watchedAtUpdates.Add(e.ToList()));
            Mocker.GetMock<IMediaFileService>().Setup(s => s.GetFilesBySeriesIds(It.IsAny<List<int>>())).Returns(() => _files);
        }

        private void GivenList(int id, WatchedHandlingType handling, Action<ImportListDefinition> configure = null)
        {
            var list = new ImportListDefinition { Id = id, EnableAutomaticAdd = true, WatchedHandling = handling };
            configure?.Invoke(list);
            _lists.Add(list);
        }

        private void GivenItem(int listId, int progress, ImportListEntryStatus status = ImportListEntryStatus.Active, int aniDbId = AniDbId)
        {
            _items.Add(new ImportListItemInfo
            {
                ImportListId = listId,
                AniDbId = aniDbId,
                AniListId = AniListId,
                WatchedEpisodes = progress,
                EntryStatus = status
            });
        }

        private static bool Ids(IEnumerable<int> actual, IEnumerable<int> expected) =>
            actual.OrderBy(i => i).SequenceEqual(expected);

        private void VerifyUnmonitored(IEnumerable<int> expected) =>
            Mocker.GetMock<IEpisodeService>().Verify(s => s.SetMonitored(It.Is<IEnumerable<int>>(i => Ids(i, expected)), false), Times.Once());

        private void VerifyNothingUnmonitored() =>
            Mocker.GetMock<IEpisodeService>().Verify(s => s.SetMonitored(It.IsAny<IEnumerable<int>>(), false), Times.Never());

        private void VerifyNoFileDeleted() =>
            Mocker.GetMock<IDeleteMediaFiles>().Verify(d => d.DeleteEpisodeFile(It.IsAny<Series>(), It.IsAny<EpisodeFile>()), Times.Never());

        private void VerifyFileDeleted(int fileId, Times times) =>
            Mocker.GetMock<IDeleteMediaFiles>().Verify(d => d.DeleteEpisodeFile(_series, It.Is<EpisodeFile>(f => f.Id == fileId)), times);

        private void VerifyNoSeriesDeleted() =>
            Mocker.GetMock<ISeriesService>().Verify(s => s.DeleteSeries(It.IsAny<List<int>>(), It.IsAny<bool>(), It.IsAny<bool>()), Times.Never());

        [Test]
        public void should_unmonitor_watched_episodes()
        {
            GivenList(1, WatchedHandlingType.Unmonitor);
            GivenItem(1, 21);

            Subject.SyncWatched();

            VerifyUnmonitored(Enumerable.Range(1, 21));
            VerifyNoFileDeleted();
        }

        [Test]
        public void should_use_lowest_progress_across_lists()
        {
            GivenList(1, WatchedHandlingType.Unmonitor);
            GivenList(2, WatchedHandlingType.Unmonitor);
            GivenItem(1, 21);
            GivenItem(2, 10);

            Subject.SyncWatched();

            VerifyUnmonitored(Enumerable.Range(1, 10));
        }

        [Test]
        public void should_not_delete_when_another_list_has_not_watched()
        {
            GivenList(1, WatchedHandlingType.DeleteFilesAndSeries);
            GivenList(2, WatchedHandlingType.DeleteFilesAndSeries);
            GivenItem(1, 24, ImportListEntryStatus.Completed);
            GivenItem(2, 0);

            Subject.SyncWatched();

            VerifyNothingUnmonitored();
            VerifyNoFileDeleted();
            VerifyNoSeriesDeleted();
        }

        [Test]
        public void should_apply_most_conservative_handling()
        {
            GivenList(1, WatchedHandlingType.DeleteFiles);
            GivenList(2, WatchedHandlingType.Unmonitor);
            GivenItem(1, 0, ImportListEntryStatus.Completed);
            GivenItem(2, 0, ImportListEntryStatus.Completed);

            Subject.SyncWatched();

            VerifyUnmonitored(Enumerable.Range(1, 24));
            VerifyNoFileDeleted();
        }

        [Test]
        public void should_delete_files_of_watched_episodes()
        {
            GivenList(1, WatchedHandlingType.DeleteFiles);
            GivenItem(1, 2);

            Subject.SyncWatched();

            VerifyFileDeleted(1, Times.Once());
            VerifyFileDeleted(2, Times.Once());
            Mocker.GetMock<IDeleteMediaFiles>().Verify(d => d.DeleteEpisodeFile(It.IsAny<Series>(), It.IsAny<EpisodeFile>()), Times.Exactly(2));
        }

        [Test]
        public void should_keep_multi_episode_file_until_all_episodes_watched()
        {
            _episodes[2].EpisodeFileId = 2;
            GivenList(1, WatchedHandlingType.DeleteFiles);
            GivenItem(1, 2);

            Subject.SyncWatched();

            VerifyFileDeleted(1, Times.Once());
            VerifyFileDeleted(2, Times.Never());
        }

        [Test]
        public void should_wait_for_grace_period()
        {
            _episodes[0].WatchedAt = DateTime.UtcNow.AddDays(-4);
            GivenList(1, WatchedHandlingType.DeleteFiles, l => l.WatchedDeleteGraceDays = 3);
            GivenItem(1, 2);

            Subject.SyncWatched();

            VerifyFileDeleted(1, Times.Once());
            VerifyFileDeleted(2, Times.Never());
            _watchedAtUpdates.Single().Should().ContainSingle(e => e.Id == 2 && e.WatchedAt != null);
        }

        [Test]
        public void should_clear_watched_at_when_progress_drops()
        {
            _episodes[4].WatchedAt = DateTime.UtcNow.AddDays(-1);
            GivenList(1, WatchedHandlingType.Unmonitor);
            GivenItem(1, 3);

            Subject.SyncWatched();

            _watchedAtUpdates.Single().Should().ContainSingle(e => e.Id == 5 && e.WatchedAt == null);
        }

        [Test]
        public void should_remove_series_finished_on_every_list()
        {
            GivenList(1, WatchedHandlingType.DeleteFilesAndSeries);
            GivenList(2, WatchedHandlingType.DeleteFilesAndSeries);
            GivenItem(1, 0, ImportListEntryStatus.Completed);
            GivenItem(2, 0, ImportListEntryStatus.Completed);

            Subject.SyncWatched();

            Mocker.GetMock<ISeriesService>().Verify(s => s.DeleteSeries(It.Is<List<int>>(i => i.SequenceEqual(new[] { 1 })), true, false), Times.Once());
            VerifyNoFileDeleted();
        }

        [TestCase(false)]
        [TestCase(true)]
        public void should_count_dropped_as_finished_only_when_enabled(bool treatDropped)
        {
            GivenList(1, WatchedHandlingType.DeleteFilesAndSeries, l => l.TreatDroppedAsWatched = treatDropped);
            GivenItem(1, 3, ImportListEntryStatus.Dropped);

            Subject.SyncWatched();

            if (treatDropped)
            {
                Mocker.GetMock<ISeriesService>().Verify(s => s.DeleteSeries(It.IsAny<List<int>>(), true, false), Times.Once());
                VerifyNoFileDeleted();
            }
            else
            {
                VerifyNoSeriesDeleted();
                Mocker.GetMock<IDeleteMediaFiles>().Verify(d => d.DeleteEpisodeFile(It.IsAny<Series>(), It.IsAny<EpisodeFile>()), Times.Exactly(3));
            }
        }

        [Test]
        public void should_not_remove_series_without_regular_episodes()
        {
            _episodes.Clear();
            GivenList(1, WatchedHandlingType.DeleteFilesAndSeries);
            GivenItem(1, 0, ImportListEntryStatus.Completed);

            Subject.SyncWatched();

            VerifyNoSeriesDeleted();
        }

        [Test]
        public void should_change_nothing_in_dry_run()
        {
            GivenList(1, WatchedHandlingType.DeleteFilesAndSeries, l => l.WatchedDryRun = true);
            GivenItem(1, 0, ImportListEntryStatus.Completed);

            Subject.SyncWatched();

            Mocker.GetMock<IEpisodeService>().Verify(s => s.SetMonitored(It.IsAny<IEnumerable<int>>(), It.IsAny<bool>()), Times.Never());
            VerifyNoFileDeleted();
            VerifyNoSeriesDeleted();
            Mocker.GetMock<IManageCommandQueue>().Verify(q => q.Push(It.IsAny<EpisodeSearchCommand>(), It.IsAny<CommandPriority>(), It.IsAny<CommandTrigger>()), Times.Never());
        }

        [Test]
        public void should_do_nothing_when_a_list_has_not_synced()
        {
            GivenList(1, WatchedHandlingType.Unmonitor);
            GivenList(2, WatchedHandlingType.Unmonitor);
            Mocker.GetMock<IImportListStatusService>()
                .Setup(s => s.GetListStatus(2))
                .Returns(new ImportListStatus { LastInfoSync = null });

            Subject.SyncWatched();

            Mocker.GetMock<ISeriesService>().Verify(s => s.GetAllSeries(), Times.Never());
        }

        [Test]
        public void should_search_episodes_entering_window()
        {
            _episodes[21].Monitored = false;
            _episodes[21].EpisodeFileId = 0;
            GivenList(1, WatchedHandlingType.Unmonitor, l => l.EpisodesAhead = 2);
            GivenItem(1, 21);

            Subject.SyncWatched();

            Mocker.GetMock<IEpisodeService>().Verify(s => s.SetMonitored(It.Is<IEnumerable<int>>(i => Ids(i, new[] { 22 })), true), Times.Once());
            Mocker.GetMock<IManageCommandQueue>().Verify(
                q => q.Push(It.Is<EpisodeSearchCommand>(c => c.EpisodeIds.SequenceEqual(new[] { 22 })), It.IsAny<CommandPriority>(), It.IsAny<CommandTrigger>()),
                Times.Once());
        }

        [Test]
        public void should_ignore_progress_of_item_mapped_to_another_entry()
        {
            GivenList(1, WatchedHandlingType.DeleteFilesAndSeries);
            GivenItem(1, 24, ImportListEntryStatus.Completed, aniDbId: 9999);

            Subject.SyncWatched();

            VerifyNothingUnmonitored();
            VerifyNoFileDeleted();
            VerifyNoSeriesDeleted();
        }

        [Test]
        public void should_set_add_options_for_new_series()
        {
            GivenList(1, WatchedHandlingType.Unmonitor, l => l.EpisodesAhead = 3);
            GivenList(2, WatchedHandlingType.Unmonitor, l => l.EpisodesAhead = 5);
            GivenItem(1, 4);
            GivenItem(2, 7);
            var added = new Series { AniDbId = AniDbId, AddOptions = new AddSeriesOptions() };

            Subject.ApplyToNewSeries(new List<Series> { added });

            added.AddOptions.WatchedEpisodes.Should().Be(4);
            added.AddOptions.EpisodesAhead.Should().Be(5);
        }

        [Test]
        public void should_not_set_add_options_in_dry_run()
        {
            GivenList(1, WatchedHandlingType.Unmonitor, l =>
            {
                l.EpisodesAhead = 3;
                l.WatchedDryRun = true;
            });
            GivenList(2, WatchedHandlingType.Unmonitor, l => l.EpisodesAhead = 5);
            GivenItem(1, 4);
            GivenItem(2, 7);
            var added = new Series { AniDbId = AniDbId, AddOptions = new AddSeriesOptions() };

            Subject.ApplyToNewSeries(new List<Series> { added });

            added.AddOptions.WatchedEpisodes.Should().Be(0);
            added.AddOptions.EpisodesAhead.Should().Be(0);
        }
    }
}
