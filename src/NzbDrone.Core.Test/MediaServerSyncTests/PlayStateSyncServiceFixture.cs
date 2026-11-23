using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Http;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.MediaServerSync;
using NzbDrone.Core.Notifications;
using NzbDrone.Core.Notifications.Emby;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Core.Tv;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.MediaServerSyncTests
{
    [TestFixture]
    public class PlayStateSyncServiceFixture : CoreTest<PlayStateSyncService>
    {
        private const int TargetId = 9;
        private const int OtherTargetId = 10;

        private List<Series> _series;
        private List<EpisodeFile> _files;
        private List<Episode> _episodes;
        private List<MediaBrowserItem> _played;
        private List<MediaServerSyncState> _states;
        private List<NotificationStatus> _blocked;
        private MediaBrowserSettings _settings;

        private Mock<MediaBrowserProxy> _proxy;
        private Mock<IProgressTarget> _target;
        private Mock<IProgressTarget> _otherTarget;
        private ProgressNotification _targetNotification;
        private ProgressNotification _otherNotification;

        [SetUp]
        public void Setup()
        {
            _settings = new MediaBrowserSettings { Host = "jellyfin", ApiKey = "k", UserId = "u", MapFrom = "/anime", MapTo = "/media/anime" };

            // EpisodeFile.Path is never loaded from the database; only RelativePath is set.
            _series = new List<Series>
            {
                new() { Id = 1, AniDbId = 10, Title = "A", Path = "/anime/A", EpisodeCount = 12 },
                new() { Id = 2, AniDbId = 20, Title = "B", Path = "/anime/B", EpisodeCount = 12 }
            };

            _files = new List<EpisodeFile>
            {
                new() { Id = 1, SeriesId = 1, RelativePath = "e2.mkv" },
                new() { Id = 2, SeriesId = 1, RelativePath = "e3.mkv" },
                new() { Id = 3, SeriesId = 1, RelativePath = "e12.mkv" },
                new() { Id = 4, SeriesId = 1, RelativePath = "special.mkv" },
                new() { Id = 5, SeriesId = 2, RelativePath = "e1.mkv" }
            };

            _episodes = new List<Episode>
            {
                new() { SeriesId = 1, AniDbEpisodeNumber = "2", EpisodeFileId = 1 },
                new() { SeriesId = 1, AniDbEpisodeNumber = "3", EpisodeFileId = 2 },
                new() { SeriesId = 1, AniDbEpisodeNumber = "12", EpisodeFileId = 3 },
                new() { SeriesId = 1, AniDbEpisodeNumber = "99", EpisodeType = AniDbEpisodeType.Special, EpisodeFileId = 4 },
                new() { SeriesId = 2, AniDbEpisodeNumber = "1", EpisodeFileId = 5 }
            };

            _played = new List<MediaBrowserItem>();
            _states = new List<MediaServerSyncState>();
            _blocked = new List<NotificationStatus>();
            _target = new Mock<IProgressTarget>();
            _otherTarget = new Mock<IProgressTarget>();
            _targetNotification = new ProgressNotification(_target.Object) { Definition = new NotificationDefinition { Id = TargetId, Name = "Target" } };
            _otherNotification = new ProgressNotification(_otherTarget.Object) { Definition = new NotificationDefinition { Id = OtherTargetId, Name = "Other" } };

            var factory = Mocker.GetMock<INotificationFactory>();
            factory.Setup(f => f.All()).Returns(new List<NotificationDefinition> { new() { Id = 5, Name = "Jellyfin", Settings = _settings } });
            factory.Setup(f => f.GetAvailableProviders()).Returns(() => new List<INotification> { _targetNotification });

            Mocker.GetMock<INotificationStatusService>().Setup(s => s.GetBlockedProviders()).Returns(() => _blocked);

            Mocker.GetMock<ISeriesService>().Setup(s => s.GetAllSeries()).Returns(() => _series.ToList());
            Mocker.GetMock<IMediaFileService>().Setup(m => m.GetFilesBySeriesIds(It.IsAny<List<int>>())).Returns<List<int>>(ids => _files.Where(f => ids.Contains(f.SeriesId)).ToList());
            Mocker.GetMock<IEpisodeService>().Setup(e => e.GetEpisodesBySeries(It.IsAny<List<int>>())).Returns<List<int>>(ids => _episodes.Where(e => ids.Contains(e.SeriesId)).ToList());

            var repo = Mocker.GetMock<IMediaServerSyncStateRepository>();
            repo.Setup(r => r.FindByNotification(5)).Returns(() => _states.ToList());
            repo.Setup(r => r.Insert(It.IsAny<MediaServerSyncState>())).Callback<MediaServerSyncState>(s => _states.Add(s)).Returns<MediaServerSyncState>(s => s);

            // AutoMoqer builds mocks without constructor arguments, which the proxy needs.
            _proxy = new Mock<MediaBrowserProxy>(Mock.Of<IHttpClient>(), null);
            Mocker.SetConstant(_proxy.Object);
            _proxy.Setup(p => p.GetPlayedItems(_settings, It.IsAny<DateTime?>())).Returns(() => _played.ToList());

            GivenCursor(TargetId, DateTime.UtcNow.AddHours(-1));
        }

        private MediaServerSyncState GivenCursor(int targetId, DateTime at)
        {
            var cursor = new MediaServerSyncState { NotificationId = 5, Kind = MediaServerSyncKind.PlayStateCursor, WatchOrderId = targetId, LastSyncedAt = at };
            _states.Add(cursor);

            return cursor;
        }

        private void GivenPlayed(params string[] paths)
        {
            _played = paths.Select(p => new MediaBrowserItem { Path = $"/media/anime/{p}" }).ToList();
        }

        private void GivenTargets(params ProgressNotification[] targets)
        {
            Mocker.GetMock<INotificationFactory>().Setup(f => f.GetAvailableProviders()).Returns(targets.Cast<INotification>().ToList());
        }

        [Test]
        public void should_map_played_path_to_episode_and_update_targets()
        {
            GivenPlayed("A/e2.mkv", "A/e3.mkv", "A/special.mkv", "unknown/e1.mkv");

            Subject.Execute(new PlayStateSyncCommand());

            // highest regular episode of entry A; the special and the unknown file are ignored, B was not played
            _target.Verify(t => t.UpdateProgress(_series[0], 3, false), Times.Once());
            _target.Verify(t => t.UpdateProgress(It.IsAny<Series>(), It.IsAny<int>(), It.IsAny<bool>()), Times.Once());
        }

        [Test]
        public void should_set_completed_at_episode_count()
        {
            GivenPlayed("A/e12.mkv", "B/e1.mkv");

            Subject.Execute(new PlayStateSyncCommand());

            _target.Verify(t => t.UpdateProgress(_series[0], 12, true), Times.Once());
            _target.Verify(t => t.UpdateProgress(_series[1], 1, false), Times.Once());
        }

        [Test]
        public void should_not_lower_remote_progress()
        {
            // remote is at 5: playing episode 3 writes nothing; playing 6 writes 6; the last episode completes
            ProgressRule.Decide(_series[0], 3, false, 5, false).Should().BeNull();
            ProgressRule.Decide(_series[0], 6, false, 5, false).Should().Be((6, false));
            ProgressRule.Decide(_series[0], 3, false, 12, true).Should().BeNull();
            ProgressRule.Decide(_series[0], 12, true, 5, false).Should().Be((12, true));
            ProgressRule.Decide(_series[0], 12, true, 12, false).Should().Be((12, true));
        }

        [Test]
        public void should_keep_completed_status_when_the_entry_is_already_completed()
        {
            // a longer remote count (e.g. a split cour) must not flip a completed entry back to current
            ProgressRule.Decide(_series[0], 11, false, 10, true).Should().Be((11, true));
        }

        [Test]
        public void should_advance_the_cursor_of_the_target()
        {
            var cursor = _states.Single();
            var before = cursor.LastSyncedAt;
            GivenPlayed("A/e2.mkv");

            Subject.Execute(new PlayStateSyncCommand());

            // the poll starts where the last one began, and updates the same row
            _proxy.Verify(p => p.GetPlayedItems(_settings, before.AddMinutes(-5)), Times.Once());
            Mocker.GetMock<IMediaServerSyncStateRepository>().Verify(r => r.Update(cursor), Times.Once());
            _states.Should().HaveCount(1);
            cursor.LastSyncedAt.Should().BeAfter(before).And.BeCloseTo(DateTime.UtcNow, TimeSpan.FromMinutes(1));
        }

        [Test]
        public void should_start_a_new_target_at_now_without_reading_history()
        {
            _states.Clear();
            GivenPlayed("A/e2.mkv");

            Subject.Execute(new PlayStateSyncCommand());

            _proxy.Verify(p => p.GetPlayedItems(It.IsAny<MediaBrowserSettings>(), It.IsAny<DateTime?>()), Times.Never());
            _target.Verify(t => t.UpdateProgress(It.IsAny<Series>(), It.IsAny<int>(), It.IsAny<bool>()), Times.Never());

            var cursor = _states.Should().ContainSingle().Which;
            cursor.Kind.Should().Be(MediaServerSyncKind.PlayStateCursor);
            cursor.NotificationId.Should().Be(5);
            cursor.WatchOrderId.Should().Be(TargetId);
            cursor.LastSyncedAt.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromMinutes(1));
        }

        [Test]
        public void should_keep_the_cursor_of_a_failing_target_but_advance_the_others()
        {
            var failingCursor = _states.Single();
            var before = failingCursor.LastSyncedAt;
            var otherCursor = GivenCursor(OtherTargetId, before);
            GivenTargets(_targetNotification, _otherNotification);
            GivenPlayed("A/e2.mkv");
            _target.Setup(t => t.UpdateProgress(It.IsAny<Series>(), It.IsAny<int>(), It.IsAny<bool>())).Throws(new InvalidOperationException("remote down"));

            Subject.Execute(new PlayStateSyncCommand());

            ExceptionVerification.ExpectedWarns(1);
            failingCursor.LastSyncedAt.Should().Be(before);
            otherCursor.LastSyncedAt.Should().BeAfter(before);
            _otherTarget.Verify(t => t.UpdateProgress(_series[0], 2, false), Times.Once());
            Mocker.GetMock<INotificationStatusService>().Verify(s => s.RecordFailure(TargetId, It.IsAny<TimeSpan>()), Times.Once());
            Mocker.GetMock<INotificationStatusService>().Verify(s => s.RecordSuccess(OtherTargetId), Times.Once());
        }

        private static HttpException Http(HttpStatusCode code)
        {
            var request = new HttpRequest("http://remote");

            return new HttpException(request, new HttpResponse(request, new HttpHeader(), string.Empty, code));
        }

        [Test]
        public void should_skip_an_entry_the_remote_rejects_and_keep_going()
        {
            _target.Setup(t => t.UpdateProgress(_series[0], It.IsAny<int>(), It.IsAny<bool>())).Throws(Http(HttpStatusCode.NotFound));
            GivenPlayed("A/e2.mkv", "B/e1.mkv");
            var cursor = _states.Single();
            var before = cursor.LastSyncedAt;

            Subject.Execute(new PlayStateSyncCommand());

            ExceptionVerification.ExpectedWarns(1);
            _target.Verify(t => t.UpdateProgress(_series[1], 1, false), Times.Once());
            cursor.LastSyncedAt.Should().BeAfter(before);
            Mocker.GetMock<INotificationStatusService>().Verify(s => s.RecordFailure(It.IsAny<int>(), It.IsAny<TimeSpan>()), Times.Never());
        }

        [TestCase(HttpStatusCode.Unauthorized)]
        [TestCase(HttpStatusCode.InternalServerError)]
        public void should_fail_the_target_on_unauthorized_or_server_errors(HttpStatusCode code)
        {
            _target.Setup(t => t.UpdateProgress(It.IsAny<Series>(), It.IsAny<int>(), It.IsAny<bool>())).Throws(Http(code));
            GivenPlayed("A/e2.mkv");
            var cursor = _states.Single();
            var before = cursor.LastSyncedAt;

            Subject.Execute(new PlayStateSyncCommand());

            ExceptionVerification.ExpectedWarns(1);
            cursor.LastSyncedAt.Should().Be(before);
            Mocker.GetMock<INotificationStatusService>().Verify(s => s.RecordFailure(TargetId, It.IsAny<TimeSpan>()), Times.Once());
        }

        [Test]
        public void should_skip_targets_that_are_backing_off()
        {
            _blocked.Add(new NotificationStatus { ProviderId = TargetId });
            GivenPlayed("A/e2.mkv");

            Subject.Execute(new PlayStateSyncCommand());

            _proxy.Verify(p => p.GetPlayedItems(It.IsAny<MediaBrowserSettings>(), It.IsAny<DateTime?>()), Times.Never());
            _target.Verify(t => t.UpdateProgress(It.IsAny<Series>(), It.IsAny<int>(), It.IsAny<bool>()), Times.Never());
        }

        [Test]
        public void should_only_feed_targets_whose_tags_match_the_entry()
        {
            var tagged = new ProgressNotification(_otherTarget.Object) { Definition = new NotificationDefinition { Id = OtherTargetId, Name = "Other", Tags = new HashSet<int> { 7 } } };
            GivenCursor(OtherTargetId, DateTime.UtcNow.AddHours(-1));
            GivenTargets(_targetNotification, tagged);
            _series[0].Tags = new HashSet<int> { 7 };
            GivenPlayed("A/e2.mkv", "B/e1.mkv");

            Subject.Execute(new PlayStateSyncCommand());

            _otherTarget.Verify(t => t.UpdateProgress(_series[0], 2, false), Times.Once());
            _otherTarget.Verify(t => t.UpdateProgress(_series[1], It.IsAny<int>(), It.IsAny<bool>()), Times.Never());
            _target.Verify(t => t.UpdateProgress(It.IsAny<Series>(), It.IsAny<int>(), It.IsAny<bool>()), Times.Exactly(2));
        }

        [Test]
        public void should_not_poll_without_targets()
        {
            GivenTargets();

            Subject.Execute(new PlayStateSyncCommand());

            _proxy.Verify(p => p.GetPlayedItems(It.IsAny<MediaBrowserSettings>(), It.IsAny<DateTime?>()), Times.Never());
        }

        [Test]
        public void should_treat_progress_target_connections_as_enabled_without_triggers()
        {
            new NotificationDefinition { Settings = new Notifications.AniListProgress.AniListProgressSettings() }.Enable.Should().BeTrue();
            new NotificationDefinition { Settings = new MediaBrowserSettings() }.Enable.Should().BeFalse();
        }

        // A notification that is also a progress target.
        private class ProgressNotification : NotificationBase<MediaBrowserSettings>, IProgressTarget
        {
            private readonly IProgressTarget _inner;

            public ProgressNotification(IProgressTarget inner)
            {
                _inner = inner;
            }

            public override string Name => "Target";
            public override string Link => string.Empty;

            public void UpdateProgress(Series entry, int watchedEpisodeNumber, bool completed) => _inner.UpdateProgress(entry, watchedEpisodeNumber, completed);

            public override FluentValidation.Results.ValidationResult Test() => new();
        }
    }
}
