using System.Collections.Generic;
using System.Linq;
using System.Net;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Http;
using NzbDrone.Core.Franchises;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.MediaServerSync;
using NzbDrone.Core.Notifications;
using NzbDrone.Core.Notifications.Emby;
using NzbDrone.Core.Notifications.Plex;
using NzbDrone.Core.Notifications.Plex.Server;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Core.Tv;
using NzbDrone.Core.WatchOrders;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.MediaServerSyncTests
{
    [TestFixture]
    public class MediaServerSyncServiceFixture : CoreTest<MediaServerSyncService>
    {
        private MediaBrowserSettings _settings;
        private List<MediaBrowserItem> _library;
        private List<Series> _series;
        private List<Episode> _episodes;
        private List<EpisodeFile> _files;
        private List<WatchOrderItem> _order;
        private List<Franchise> _franchises;
        private List<MediaServerSyncState> _states;
        private List<MediaBrowserPlaylistItem> _remotePlaylist;
        private List<PlexSectionItem> _plexShows;
        private List<PlexSectionItem> _plexEpisodes;
        private List<PlexSectionItem> _plexMovies;

        private Mock<MediaBrowserProxy> _proxy;
        private Mock<IPlexServerProxy> _plex;

        [SetUp]
        public void Setup()
        {
            _settings = new MediaBrowserSettings { Host = "jellyfin", ApiKey = "k", SyncCollections = true, SyncWatchOrderPlaylists = true, UserId = "u" };

            // EpisodeFile.Path is never loaded from the database; only RelativePath is set.
            _series = new List<Series>
            {
                new() { Id = 1, AniDbId = 10, FranchiseId = 1, Path = "/anime/A" },
                new() { Id = 2, AniDbId = 20, FranchiseId = 1, Path = "/anime/B" }
            };

            _episodes = new List<Episode>
            {
                new() { SeriesId = 1, AniDbEpisodeNumber = "1", EpisodeFileId = 1 },
                new() { SeriesId = 2, AniDbEpisodeNumber = "1", EpisodeFileId = 2 }
            };

            _files = new List<EpisodeFile>
            {
                new() { Id = 1, RelativePath = "e1.mkv" },
                new() { Id = 2, RelativePath = "e1.mkv" }
            };

            _library = new List<MediaBrowserItem>
            {
                new() { Id = "sA", Path = "/anime/A" },
                new() { Id = "sB", Path = "/anime/B" },
                new() { Id = "eA", Path = "/anime/A/e1.mkv" },
                new() { Id = "eB", Path = "/anime/B/e1.mkv" }
            };

            // watch order: B before A
            _order = new List<WatchOrderItem>
            {
                new() { Position = 1, AniDbId = 20, AniDbEpisodeNumber = "1" },
                new() { Position = 2, AniDbId = 10, AniDbEpisodeNumber = "1" }
            };

            _franchises = new List<Franchise> { new() { Id = 1, Title = "Frieren" } };
            _states = new List<MediaServerSyncState>();
            _remotePlaylist = new List<MediaBrowserPlaylistItem>
            {
                new() { Id = "eB", PlaylistItemId = "pB" },
                new() { Id = "eA", PlaylistItemId = "pA" }
            };

            Mocker.GetMock<INotificationFactory>()
                  .Setup(f => f.All())
                  .Returns(() => new List<NotificationDefinition> { new() { Id = 5, Name = "Jellyfin", Settings = _settings } });

            Mocker.GetMock<IFranchiseService>().Setup(f => f.All()).Returns(() => _franchises.ToList());
            Mocker.GetMock<ISeriesService>().Setup(s => s.FindByFranchiseId(1)).Returns(() => _series.ToList());
            Mocker.GetMock<IEpisodeService>().Setup(e => e.GetEpisodesBySeries(It.IsAny<List<int>>())).Returns(() => _episodes.ToList());
            Mocker.GetMock<IMediaFileService>().Setup(m => m.GetFilesBySeriesIds(It.IsAny<List<int>>())).Returns(() => _files.ToList());

            Mocker.GetMock<IWatchOrderService>()
                  .Setup(w => w.GetForFranchise(1))
                  .Returns(() => new List<WatchOrder> { new() { Id = 7, FranchiseId = 1, Name = "Release", Items = _order.ToList() } });

            var repo = Mocker.GetMock<IMediaServerSyncStateRepository>();
            repo.Setup(r => r.FindByFranchise(5, It.IsAny<int>())).Returns<int, int>((_, f) => _states.Where(s => s.FranchiseId == f).ToList());
            repo.Setup(r => r.FindByNotification(5)).Returns(() => _states.ToList());
            repo.Setup(r => r.Insert(It.IsAny<MediaServerSyncState>()))
                .Callback<MediaServerSyncState>(s =>
                {
                    s.Id = _states.Count + 1;
                    _states.Add(s);
                })
                .Returns<MediaServerSyncState>(s => s);
            repo.Setup(r => r.Delete(It.IsAny<MediaServerSyncState>())).Callback<MediaServerSyncState>(s => _states.Remove(s));
            repo.Setup(r => r.DeleteMany(It.IsAny<List<MediaServerSyncState>>())).Callback<List<MediaServerSyncState>>(l => _states.RemoveAll(l.Contains));

            // AutoMoqer builds mocks without constructor arguments, which the proxy needs.
            _proxy = new Mock<MediaBrowserProxy>(Mock.Of<IHttpClient>(), null);
            Mocker.SetConstant(_proxy.Object);
            _proxy.Setup(p => p.GetLibraryItems(It.IsAny<MediaBrowserSettings>())).Returns(() => _library);
            _proxy.Setup(p => p.CreateCollection(It.IsAny<MediaBrowserSettings>(), It.IsAny<string>(), It.IsAny<IEnumerable<string>>())).Returns("collection-1");
            _proxy.Setup(p => p.CreatePlaylist(It.IsAny<MediaBrowserSettings>(), It.IsAny<string>(), It.IsAny<IEnumerable<string>>())).Returns("playlist-1");
            _proxy.Setup(p => p.GetPlaylistItems(It.IsAny<MediaBrowserSettings>(), "playlist-1")).Returns(() => _remotePlaylist.ToList());
        }

        private static bool Ids(IEnumerable<string> actual, params string[] expected) => actual.SequenceEqual(expected);

        private static HttpException Http(HttpStatusCode code)
        {
            var request = new HttpRequest("http://jellyfin");

            return new HttpException(request, new HttpResponse(request, new HttpHeader(), string.Empty, code));
        }

        private void AddSeriesC()
        {
            _series.Add(new Series { Id = 3, AniDbId = 30, FranchiseId = 1, Path = "/anime/C" });
            _episodes.Add(new Episode { SeriesId = 3, AniDbEpisodeNumber = "1", EpisodeFileId = 3 });
            _files.Add(new EpisodeFile { Id = 3, RelativePath = "e1.mkv" });
            _library.Add(new MediaBrowserItem { Id = "sC", Path = "/anime/C" });
            _library.Add(new MediaBrowserItem { Id = "eC", Path = "/anime/C/e1.mkv" });
        }

        [Test]
        public void should_create_collection_once_and_update_later()
        {
            Subject.Sync(new[] { 1 });

            _proxy.Verify(p => p.CreateCollection(_settings, "Frieren", It.Is<IEnumerable<string>>(i => Ids(i, "sA", "sB"))), Times.Once());

            AddSeriesC();

            Subject.Sync(new[] { 1 });

            _proxy.Verify(p => p.CreateCollection(It.IsAny<MediaBrowserSettings>(), It.IsAny<string>(), It.IsAny<IEnumerable<string>>()), Times.Once());
            _proxy.Verify(p => p.AddToCollection(_settings, "collection-1", It.Is<IEnumerable<string>>(i => Ids(i, "sC"))), Times.Once());
            _proxy.Verify(p => p.RemoveFromCollection(It.IsAny<MediaBrowserSettings>(), It.IsAny<string>(), It.IsAny<IEnumerable<string>>()), Times.Never());
        }

        [Test]
        public void should_create_playlist_in_watch_order_using_relative_paths()
        {
            Subject.Sync(new[] { 1 });

            _proxy.Verify(p => p.CreatePlaylist(_settings, "Frieren — Release", It.Is<IEnumerable<string>>(i => Ids(i, "eB", "eA"))), Times.Once());
        }

        [Test]
        public void should_skip_when_hash_unchanged()
        {
            Subject.Sync(new[] { 1 });
            Subject.Sync(new[] { 1 });

            _proxy.Verify(p => p.CreateCollection(It.IsAny<MediaBrowserSettings>(), It.IsAny<string>(), It.IsAny<IEnumerable<string>>()), Times.Once());
            _proxy.Verify(p => p.CreatePlaylist(It.IsAny<MediaBrowserSettings>(), It.IsAny<string>(), It.IsAny<IEnumerable<string>>()), Times.Once());
            _proxy.Verify(p => p.AddToCollection(It.IsAny<MediaBrowserSettings>(), It.IsAny<string>(), It.IsAny<IEnumerable<string>>()), Times.Never());
            _proxy.Verify(p => p.GetPlaylistItems(It.IsAny<MediaBrowserSettings>(), It.IsAny<string>()), Times.Never());
            Mocker.GetMock<IMediaServerSyncStateRepository>().Verify(r => r.Update(It.IsAny<MediaServerSyncState>()), Times.Never());
        }

        [Test]
        public void should_skip_items_not_found_by_path()
        {
            _library.RemoveAll(i => i.Id == "eA" || i.Id == "sA");

            Subject.Sync(new[] { 1 });

            _proxy.Verify(p => p.CreateCollection(_settings, "Frieren", It.Is<IEnumerable<string>>(i => Ids(i, "sB"))), Times.Once());
            _proxy.Verify(p => p.CreatePlaylist(_settings, "Frieren — Release", It.Is<IEnumerable<string>>(i => Ids(i, "eB"))), Times.Once());
        }

        [Test]
        public void should_recreate_playlist_when_order_changed()
        {
            Subject.Sync(new[] { 1 });

            _order[0].Position = 2;
            _order[1].Position = 1;

            Subject.Sync(new[] { 1 });

            _proxy.Verify(p => p.DeleteItem(_settings, "playlist-1"), Times.Once());
            _proxy.Verify(p => p.CreatePlaylist(_settings, "Frieren — Release", It.Is<IEnumerable<string>>(i => Ids(i, "eA", "eB"))), Times.Once());
        }

        [Test]
        public void should_append_to_playlist_when_existing_prefix_matches()
        {
            Subject.Sync(new[] { 1 });

            AddSeriesC();
            _order.Add(new WatchOrderItem { Position = 3, AniDbId = 30, AniDbEpisodeNumber = "1" });

            Subject.Sync(new[] { 1 });

            _proxy.Verify(p => p.AddToPlaylist(_settings, "playlist-1", It.Is<IEnumerable<string>>(i => Ids(i, "eC"))), Times.Once());
            _proxy.Verify(p => p.DeleteItem(It.IsAny<MediaBrowserSettings>(), "playlist-1"), Times.Never());
        }

        [Test]
        public void should_recreate_collection_when_it_is_gone_on_the_server()
        {
            Subject.Sync(new[] { 1 });

            _proxy.Setup(p => p.AddToCollection(It.IsAny<MediaBrowserSettings>(), "collection-1", It.IsAny<IEnumerable<string>>())).Throws(Http(HttpStatusCode.BadRequest));

            AddSeriesC();

            Subject.Sync(new[] { 1 });

            _proxy.Verify(p => p.CreateCollection(_settings, "Frieren", It.Is<IEnumerable<string>>(i => Ids(i, "sA", "sB", "sC"))), Times.Once());
            _proxy.Verify(p => p.DeleteItem(_settings, "collection-1"), Times.Once());
        }

        [Test]
        public void should_sync_plex_collection()
        {
            var plex = UsePlex();

            Subject.Sync(new[] { 1 });

            _plex.Verify(p => p.CreateCollection(plex, 1, 2, "Frieren", "machine", It.Is<IEnumerable<string>>(i => Ids(i, "100", "101"))), Times.Once());
            _plex.Verify(p => p.CreatePlaylist(plex, "Frieren — Release", "machine", It.Is<IEnumerable<string>>(i => Ids(i, "201", "200"))), Times.Once());
            _states.Should().Contain(s => s.Kind == MediaServerSyncKind.Collection && s.WatchOrderId == -1 && s.RemoteId == "plex-collection");

            AddPlexSeriesC();

            Subject.Sync(new[] { 1 });

            _plex.Verify(p => p.CreateCollection(It.IsAny<PlexServerSettings>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<IEnumerable<string>>()), Times.Once());
            _plex.Verify(p => p.AddToCollection(plex, "plex-collection", "machine", It.Is<IEnumerable<string>>(i => Ids(i, "102"))), Times.Once());
            _plex.Verify(p => p.ReplacePlaylist(plex, "plex-playlist", "Frieren — Release", "machine", It.IsAny<IEnumerable<string>>()), Times.Never());
        }

        [Test]
        public void should_create_one_plex_collection_per_library()
        {
            var plex = UsePlex();

            AddPlexMovie();

            Subject.Sync(new[] { 1 });

            _plex.Verify(p => p.CreateCollection(plex, 1, 2, "Frieren", "machine", It.Is<IEnumerable<string>>(i => Ids(i, "100", "101"))), Times.Once());
            _plex.Verify(p => p.CreateCollection(plex, 2, 1, "Frieren", "machine", It.Is<IEnumerable<string>>(i => Ids(i, "300"))), Times.Once());

            _series.RemoveAll(s => s.Id == 3);

            Subject.Sync(new[] { 1 });

            _plex.Verify(p => p.DeleteCollection(plex, "plex-collection-2"), Times.Once());
        }

        [Test]
        public void should_warn_once_per_connection_when_the_server_is_unreachable()
        {
            var plex = UsePlex();

            _franchises.Add(new Franchise { Id = 2, Title = "Other" });
            _plex.Setup(p => p.GetMachineIdentifier(plex)).Throws(new PlexException("down"));
            _plex.Setup(p => p.GetSections(plex)).Throws(new PlexException("down"));

            Subject.Sync(new[] { 1, 2 });

            ExceptionVerification.ExpectedWarns(1);
            _plex.Verify(p => p.GetMachineIdentifier(plex), Times.Once());
            _plex.Verify(p => p.CreateCollection(It.IsAny<PlexServerSettings>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<IEnumerable<string>>()), Times.Never());
        }

        [Test]
        public void should_replace_plex_playlist_when_order_changed()
        {
            var plex = UsePlex();

            Subject.Sync(new[] { 1 });

            _order[0].Position = 2;
            _order[1].Position = 1;

            Subject.Sync(new[] { 1 });

            _plex.Verify(p => p.ReplacePlaylist(plex, "plex-playlist", "Frieren — Release", "machine", It.Is<IEnumerable<string>>(i => Ids(i, "200", "201"))), Times.Once());
            _states.Single(s => s.Kind == MediaServerSyncKind.Playlist).RemoteId.Should().Be("plex-playlist-2");
        }

        [Test]
        public void should_recreate_plex_collection_when_it_is_gone_on_the_server()
        {
            var plex = UsePlex();

            Subject.Sync(new[] { 1 });

            _plex.Setup(p => p.AddToCollection(plex, "plex-collection", "machine", It.IsAny<IEnumerable<string>>())).Throws(new PlexNotFoundException("gone"));

            AddPlexSeriesC();

            Subject.Sync(new[] { 1 });

            _plex.Verify(p => p.DeleteCollection(plex, "plex-collection"), Times.Once());
            _plex.Verify(p => p.CreateCollection(plex, 1, 2, "Frieren", "machine", It.Is<IEnumerable<string>>(i => Ids(i, "100", "101", "102"))), Times.Once());
        }

        private PlexServerSettings UsePlex()
        {
            var plex = new PlexServerSettings { Host = "plex", SyncCollections = true, SyncWatchOrderPlaylists = true };

            Mocker.GetMock<INotificationFactory>()
                  .Setup(f => f.All())
                  .Returns(() => new List<NotificationDefinition> { new() { Id = 5, Name = "Plex", Settings = plex } });

            _plexShows = new List<PlexSectionItem>
            {
                new() { Id = "100", Locations = new List<PlexSectionLocation> { new() { Path = "/anime/A" } } },
                new() { Id = "101", Locations = new List<PlexSectionLocation> { new() { Path = "/anime/B" } } }
            };

            _plexEpisodes = new List<PlexSectionItem> { PlexFile("200", "/anime/A/e1.mkv"), PlexFile("201", "/anime/B/e1.mkv") };
            _plexMovies = new List<PlexSectionItem>();

            _plex = Mocker.GetMock<IPlexServerProxy>();
            _plex.Setup(p => p.GetMachineIdentifier(plex)).Returns("machine");
            _plex.Setup(p => p.GetSections(plex)).Returns(new List<PlexSection>
            {
                new() { Id = 1, Type = "show", Locations = new List<PlexSectionLocation> { new() { Path = "/anime" } } },
                new() { Id = 2, Type = "movie", Locations = new List<PlexSectionLocation> { new() { Path = "/movies" } } }
            });
            _plex.Setup(p => p.GetSectionItems(plex, 1, 2)).Returns(() => _plexShows);
            _plex.Setup(p => p.GetSectionItems(plex, 1, 4)).Returns(() => _plexEpisodes);
            _plex.Setup(p => p.GetSectionItems(plex, 2, 1)).Returns(() => _plexMovies);
            _plex.Setup(p => p.CreateCollection(plex, 1, 2, It.IsAny<string>(), "machine", It.IsAny<IEnumerable<string>>())).Returns("plex-collection");
            _plex.Setup(p => p.CreateCollection(plex, 2, 1, It.IsAny<string>(), "machine", It.IsAny<IEnumerable<string>>())).Returns("plex-collection-2");
            _plex.Setup(p => p.CreatePlaylist(plex, It.IsAny<string>(), "machine", It.IsAny<IEnumerable<string>>())).Returns("plex-playlist");
            _plex.Setup(p => p.ReplacePlaylist(plex, "plex-playlist", It.IsAny<string>(), "machine", It.IsAny<IEnumerable<string>>())).Returns("plex-playlist-2");

            return plex;
        }

        private static PlexSectionItem PlexFile(string id, string file)
        {
            return new PlexSectionItem { Id = id, Media = new List<PlexMedia> { new() { Parts = new List<PlexMediaPart> { new() { File = file } } } } };
        }

        private void AddPlexSeriesC()
        {
            _series.Add(new Series { Id = 3, AniDbId = 30, FranchiseId = 1, Path = "/anime/C" });
            _episodes.Add(new Episode { SeriesId = 3, AniDbEpisodeNumber = "1", EpisodeFileId = 3 });
            _files.Add(new EpisodeFile { Id = 3, RelativePath = "e1.mkv" });
            _plexShows.Add(new PlexSectionItem { Id = "102", Locations = new List<PlexSectionLocation> { new() { Path = "/anime/C" } } });
            _plexEpisodes.Add(PlexFile("202", "/anime/C/e1.mkv"));
        }

        // A movie has no show item: it joins the franchise through its file, in the movie library.
        private void AddPlexMovie()
        {
            _series.Add(new Series { Id = 3, AniDbId = 30, FranchiseId = 1, Path = "/movies/C" });
            _episodes.Add(new Episode { SeriesId = 3, AniDbEpisodeNumber = "1", EpisodeFileId = 3 });
            _files.Add(new EpisodeFile { Id = 3, RelativePath = "C.mkv" });
            _plexMovies.Add(PlexFile("300", "/movies/C/C.mkv"));
        }

        [Test]
        public void should_recreate_when_franchise_title_changed()
        {
            Subject.Sync(new[] { 1 });

            _franchises[0].Title = "Sousou no Frieren";

            Subject.Sync(new[] { 1 });

            _proxy.Verify(p => p.DeleteItem(_settings, "collection-1"), Times.Once());
            _proxy.Verify(p => p.DeleteItem(_settings, "playlist-1"), Times.Once());
            _proxy.Verify(p => p.CreateCollection(_settings, "Sousou no Frieren", It.IsAny<IEnumerable<string>>()), Times.Once());
            _proxy.Verify(p => p.CreatePlaylist(_settings, "Sousou no Frieren — Release", It.IsAny<IEnumerable<string>>()), Times.Once());
        }

        [Test]
        public void should_remove_remote_objects_of_franchises_that_no_longer_exist()
        {
            Subject.Sync(new[] { 1 });

            _franchises.Clear();

            Subject.Sync(new[] { 1 });

            _proxy.Verify(p => p.DeleteItem(_settings, "collection-1"), Times.Once());
            _proxy.Verify(p => p.DeleteItem(_settings, "playlist-1"), Times.Once());
            Assert.That(_states, Is.Empty);
        }

        [Test]
        public void should_remove_remote_objects_once_when_both_flags_are_off()
        {
            Subject.Sync(new[] { 1 });

            _settings.SyncCollections = false;
            _settings.SyncWatchOrderPlaylists = false;

            Subject.Sync(new[] { 1 });
            Subject.Sync(new[] { 1 });

            _proxy.Verify(p => p.DeleteItem(_settings, "collection-1"), Times.Once());
            _proxy.Verify(p => p.DeleteItem(_settings, "playlist-1"), Times.Once());
            Assert.That(_states, Is.Empty);
        }

        [Test]
        public void should_keep_syncing_other_franchises_when_one_fails()
        {
            _franchises.Add(new Franchise { Id = 2, Title = "Other" });
            Mocker.GetMock<ISeriesService>().Setup(s => s.FindByFranchiseId(1)).Throws(new System.InvalidOperationException("boom"));
            Mocker.GetMock<ISeriesService>().Setup(s => s.FindByFranchiseId(2)).Returns(new List<Series> { new() { Id = 9, AniDbId = 90, FranchiseId = 2, Path = "/anime/B" } });
            Mocker.GetMock<IEpisodeService>().Setup(e => e.GetEpisodesBySeries(It.IsAny<List<int>>())).Returns(new List<Episode>());
            Mocker.GetMock<IMediaFileService>().Setup(m => m.GetFilesBySeriesIds(It.IsAny<List<int>>())).Returns(new List<EpisodeFile>());
            Mocker.GetMock<IWatchOrderService>().Setup(w => w.GetForFranchise(2)).Returns(new List<WatchOrder>());
            Mocker.GetMock<IMediaServerSyncStateRepository>().Setup(r => r.FindByFranchise(5, 2)).Returns(new List<MediaServerSyncState>());

            Subject.Sync(new[] { 1, 2 });

            ExceptionVerification.ExpectedWarns(1);
            _proxy.Verify(p => p.CreateCollection(_settings, "Other", It.Is<IEnumerable<string>>(i => Ids(i, "sB"))), Times.Once());
        }
    }
}
