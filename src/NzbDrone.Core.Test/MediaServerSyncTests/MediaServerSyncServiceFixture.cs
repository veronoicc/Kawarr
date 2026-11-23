using System.Collections.Generic;
using System.Linq;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Http;
using NzbDrone.Core.Franchises;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.MediaServerSync;
using NzbDrone.Core.Notifications;
using NzbDrone.Core.Notifications.Emby;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Core.Tv;
using NzbDrone.Core.WatchOrders;

namespace NzbDrone.Core.Test.MediaServerSyncTests
{
    [TestFixture]
    public class MediaServerSyncServiceFixture : CoreTest<MediaServerSyncService>
    {
        private MediaBrowserSettings _settings;
        private List<MediaBrowserItem> _library;
        private List<Series> _series;
        private List<MediaServerSyncState> _states;

        private Mock<MediaBrowserProxy> _proxy;

        [SetUp]
        public void Setup()
        {
            _settings = new MediaBrowserSettings { Host = "jellyfin", ApiKey = "k", SyncCollections = true, SyncWatchOrderPlaylists = true, UserId = "u" };

            _series = new List<Series>
            {
                new() { Id = 1, AniDbId = 10, FranchiseId = 1, Path = "/anime/A" },
                new() { Id = 2, AniDbId = 20, FranchiseId = 1, Path = "/anime/B" }
            };

            _library = new List<MediaBrowserItem>
            {
                new() { Id = "sA", Path = "/anime/A" },
                new() { Id = "sB", Path = "/anime/B" },
                new() { Id = "eA", Path = "/anime/A/e1.mkv" },
                new() { Id = "eB", Path = "/anime/B/e1.mkv" }
            };

            _states = new List<MediaServerSyncState>();

            Mocker.GetMock<INotificationFactory>()
                  .Setup(f => f.All())
                  .Returns(() => new List<NotificationDefinition> { new() { Id = 5, Name = "Jellyfin", Settings = _settings } });

            Mocker.GetMock<IFranchiseService>()
                  .Setup(f => f.All())
                  .Returns(new List<Franchise> { new() { Id = 1, Title = "Frieren" } });

            Mocker.GetMock<ISeriesService>().Setup(s => s.FindByFranchiseId(1)).Returns(() => _series);

            Mocker.GetMock<IEpisodeService>()
                  .Setup(e => e.GetEpisodesBySeries(It.IsAny<List<int>>()))
                  .Returns(new List<Episode>
                  {
                      new() { SeriesId = 1, AniDbEpisodeNumber = "1", EpisodeFileId = 1 },
                      new() { SeriesId = 2, AniDbEpisodeNumber = "1", EpisodeFileId = 2 }
                  });

            Mocker.GetMock<IMediaFileService>()
                  .Setup(m => m.GetFilesBySeriesIds(It.IsAny<List<int>>()))
                  .Returns(new List<EpisodeFile>
                  {
                      new() { Id = 1, Path = "/anime/A/e1.mkv" },
                      new() { Id = 2, Path = "/anime/B/e1.mkv" }
                  });

            // watch order: B before A
            Mocker.GetMock<IWatchOrderService>()
                  .Setup(w => w.GetForFranchise(1))
                  .Returns(new List<WatchOrder>
                  {
                      new()
                      {
                          Id = 7,
                          FranchiseId = 1,
                          Name = "Release",
                          Items = new List<WatchOrderItem>
                          {
                              new() { Position = 1, AniDbId = 20, AniDbEpisodeNumber = "1" },
                              new() { Position = 2, AniDbId = 10, AniDbEpisodeNumber = "1" }
                          }
                      }
                  });

            Mocker.GetMock<IMediaServerSyncStateRepository>()
                  .Setup(r => r.FindByFranchise(5, 1))
                  .Returns(() => _states.ToList());
            Mocker.GetMock<IMediaServerSyncStateRepository>()
                  .Setup(r => r.Insert(It.IsAny<MediaServerSyncState>()))
                  .Callback<MediaServerSyncState>(s =>
                  {
                      s.Id = _states.Count + 1;
                      _states.Add(s);
                  })
                  .Returns<MediaServerSyncState>(s => s);

            // AutoMoqer builds mocks without constructor arguments, which the proxy needs.
            _proxy = new Mock<MediaBrowserProxy>(Mock.Of<IHttpClient>(), null);
            Mocker.SetConstant(_proxy.Object);
            var proxy = _proxy;
            proxy.Setup(p => p.GetLibraryItems(It.IsAny<MediaBrowserSettings>())).Returns(() => _library);
            proxy.Setup(p => p.CreateCollection(It.IsAny<MediaBrowserSettings>(), It.IsAny<string>(), It.IsAny<IEnumerable<string>>())).Returns("collection-1");
            proxy.Setup(p => p.CreatePlaylist(It.IsAny<MediaBrowserSettings>(), It.IsAny<string>(), It.IsAny<IEnumerable<string>>())).Returns("playlist-1");
        }

        private static bool Ids(IEnumerable<string> actual, params string[] expected) => actual.SequenceEqual(expected);

        [Test]
        public void should_create_collection_once_and_update_later()
        {
            Subject.Sync(new[] { 1 });

            _proxy.Verify(p => p.CreateCollection(_settings, "Frieren", It.Is<IEnumerable<string>>(i => Ids(i, "sA", "sB"))), Times.Once());

            _series.Add(new Series { Id = 3, AniDbId = 30, FranchiseId = 1, Path = "/anime/C" });
            _library.Add(new MediaBrowserItem { Id = "sC", Path = "/anime/C" });

            Subject.Sync(new[] { 1 });

            _proxy.Verify(p => p.CreateCollection(It.IsAny<MediaBrowserSettings>(), It.IsAny<string>(), It.IsAny<IEnumerable<string>>()), Times.Once());
            _proxy.Verify(p => p.AddToCollection(_settings, "collection-1", It.Is<IEnumerable<string>>(i => Ids(i, "sC"))), Times.Once());
            _proxy.Verify(p => p.RemoveFromCollection(It.IsAny<MediaBrowserSettings>(), It.IsAny<string>(), It.IsAny<IEnumerable<string>>()), Times.Never());
        }

        [Test]
        public void should_create_playlist_in_watch_order()
        {
            Subject.Sync(new[] { 1 });

            _proxy.Verify(p => p.CreatePlaylist(_settings, "Frieren — Release", It.Is<IEnumerable<string>>(i => Ids(i, "eB", "eA"))), Times.Once());
        }

        [Test]
        public void should_skip_when_hash_unchanged()
        {
            Subject.Sync(new[] { 1 });
            Subject.Sync(new[] { 1 });

            var proxy = _proxy;
            proxy.Verify(p => p.CreateCollection(It.IsAny<MediaBrowserSettings>(), It.IsAny<string>(), It.IsAny<IEnumerable<string>>()), Times.Once());
            proxy.Verify(p => p.CreatePlaylist(It.IsAny<MediaBrowserSettings>(), It.IsAny<string>(), It.IsAny<IEnumerable<string>>()), Times.Once());
            proxy.Verify(p => p.AddToCollection(It.IsAny<MediaBrowserSettings>(), It.IsAny<string>(), It.IsAny<IEnumerable<string>>()), Times.Never());
            proxy.Verify(p => p.GetPlaylistItems(It.IsAny<MediaBrowserSettings>(), It.IsAny<string>()), Times.Never());
            Mocker.GetMock<IMediaServerSyncStateRepository>().Verify(r => r.Update(It.IsAny<MediaServerSyncState>()), Times.Never());
        }

        [Test]
        public void should_skip_items_not_found_by_path()
        {
            _library.RemoveAll(i => i.Id == "eA" || i.Id == "sA");

            Subject.Sync(new[] { 1 });

            var proxy = _proxy;
            proxy.Verify(p => p.CreateCollection(_settings, "Frieren", It.Is<IEnumerable<string>>(i => Ids(i, "sB"))), Times.Once());
            proxy.Verify(p => p.CreatePlaylist(_settings, "Frieren — Release", It.Is<IEnumerable<string>>(i => Ids(i, "eB"))), Times.Once());
        }
    }
}
