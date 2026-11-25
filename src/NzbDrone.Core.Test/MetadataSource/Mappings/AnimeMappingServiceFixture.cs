using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Http;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.MetadataSource.Mappings;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Test.Common;

namespace NzbDrone.Core.Test.MetadataSource.Mappings
{
    [TestFixture]
    public class AnimeMappingServiceFixture : CoreTest<AnimeMappingService>
    {
        private List<AnimeIdMapping> _replaced;
        private string _fribb;
        private string _animeLists;

        [SetUp]
        public void Setup()
        {
            _replaced = null;
            _fribb = ReadAllText("Files/Fribb/sample.json");
            _animeLists = ReadAllText("Files/AnimeLists/anime-list-sample.xml");

            Mocker.GetMock<IAnimeIdMappingRepository>()
                  .Setup(r => r.ReplaceAll(It.IsAny<IList<AnimeIdMapping>>()))
                  .Callback<IList<AnimeIdMapping>>(m => _replaced = m.ToList());

            Mocker.GetMock<IAnimeIdMappingRepository>()
                  .Setup(r => r.HasItems())
                  .Returns(true);

            GivenDownloads();
        }

        private void GivenDownloads()
        {
            Mocker.GetMock<IHttpClient>()
                  .Setup(c => c.Execute(It.Is<HttpRequest>(r => r.Url.FullUri.Contains("anime-list-full.json"))))
                  .Returns<HttpRequest>(r => new HttpResponse(r, new HttpHeader(), _fribb));

            Mocker.GetMock<IHttpClient>()
                  .Setup(c => c.Execute(It.Is<HttpRequest>(r => r.Url.FullUri.Contains("anime-list-master.xml"))))
                  .Returns<HttpRequest>(r => new HttpResponse(r, new HttpHeader(), _animeLists));
        }

        [Test]
        public void should_merge_fribb_and_anime_lists_by_aid()
        {
            Subject.UpdateIfStale();

            _replaced.Should().HaveCount(8);

            var snk = _replaced.Single(m => m.AniDbId == 9541);
            snk.AniListId.Should().Be(16498);
            snk.MalId.Should().Be(16498);
            snk.KitsuId.Should().Be(7442);
            snk.TvdbId.Should().Be(267440);
            snk.TmdbTvId.Should().Be(1429);
            snk.TmdbMovieId.Should().BeNull();
            snk.ImdbId.Should().Be("tt2560140");
            snk.AnimeListsMapping.DefaultTvdbSeason.Should().Be("1");
            snk.AnimeListsMapping.EpisodeOffset.Should().Be(0);
            snk.AnimeListsMapping.TmdbTvId.Should().Be(1429);
            snk.AnimeListsMapping.TmdbSeason.Should().Be(1);

            var sequel = _replaced.Single(m => m.AniDbId == 10944);
            sequel.AniListId.Should().Be(20958);
            sequel.TvdbId.Should().Be(267440);
            sequel.AnimeListsMapping.DefaultTvdbSeason.Should().Be("2");
            sequel.AnimeListsMapping.TmdbSeason.Should().Be(2);
        }

        [Test]
        public void should_leave_missing_ids_null()
        {
            _fribb = _fribb.Replace("\"anilist_id\": 154587,", "");

            Subject.UpdateIfStale();

            _replaced.Single(m => m.AniDbId == 17617).AniListId.Should().BeNull();
        }

        [Test]
        public void should_parse_explicit_and_range_mappings()
        {
            Subject.UpdateIfStale();

            var synthetic = _replaced.Single(m => m.AniDbId == 9999999).AnimeListsMapping;

            synthetic.Mappings.Should().HaveCount(2);

            var specials = synthetic.Mappings.Single(m => m.AniDbSeason == 0 && m.TvdbSeason == 0);
            specials.Explicit[4].Should().Be(22);
            specials.Explicit[13].Should().Be(0);
            specials.Explicit.Should().HaveCount(17);

            var season2 = synthetic.Mappings.Single(m => m.AniDbSeason == 0 && m.TvdbSeason == 2);
            season2.Explicit.Should().Equal(new Dictionary<int, int> { { 1, 14 }, { 2, 15 }, { 3, 16 } });

            var onePiece = _replaced.Single(m => m.AniDbId == 69).AnimeListsMapping;

            onePiece.DefaultTvdbSeason.Should().Be("a");

            var arc = onePiece.Mappings.Single(m => m.AniDbSeason == 1 && m.TmdbSeason == 2);
            arc.Start.Should().Be(62);
            arc.End.Should().Be(77);
            arc.Offset.Should().Be(-61);
            arc.Explicit.Should().BeEmpty();
        }

        [Test]
        public void should_take_first_of_plus_list_in_explicit_mapping()
        {
            _animeLists = @"<anime-list><anime anidbid=""9541"" tvdbid=""267440"" defaulttvdbseason=""1"" episodeoffset="""">
                <mapping-list><mapping anidbseason=""1"" tvdbseason=""1"">;1-1+2;2-3;</mapping></mapping-list></anime></anime-list>";

            Subject.UpdateIfStale();

            _replaced.Single(m => m.AniDbId == 9541).AnimeListsMapping.Mappings.Single().Explicit.Should().Equal(new Dictionary<int, int> { { 1, 1 }, { 2, 3 } });
        }

        [Test]
        public void should_mark_movie_entries()
        {
            Subject.UpdateIfStale();

            var movie = _replaced.Single(m => m.AniDbId == 15113);

            movie.TmdbMovieId.Should().Be(635302);
            movie.TmdbTvId.Should().BeNull();
            movie.AnimeListsMapping.IsMovie.Should().BeTrue();
        }

        [Test]
        public void should_mark_anime_lists_movie_without_fribb_match()
        {
            _fribb = "[]";
            _animeLists = @"<anime-list><anime anidbid=""100"" tvdbid=""movie"" defaulttvdbseason=""1"" episodeoffset="""" tmdbid=""12345"" imdbid=""tt1""/></anime-list>";

            Subject.UpdateIfStale();

            var movie = _replaced.Single();
            movie.AniDbId.Should().Be(100);
            movie.TvdbId.Should().BeNull();
            movie.TmdbMovieId.Should().Be(12345);
            movie.ImdbId.Should().Be("tt1");
            movie.AnimeListsMapping.IsMovie.Should().BeTrue();
        }

        [Test]
        public void should_keep_existing_rows_when_download_fails()
        {
            Mocker.GetMock<IHttpClient>()
                  .Setup(c => c.Execute(It.Is<HttpRequest>(r => r.Url.FullUri.Contains("anime-list-master.xml"))))
                  .Throws(new HttpException(new HttpRequest("https://x"), new HttpResponse(new HttpRequest("https://x"), new HttpHeader(), string.Empty, HttpStatusCode.InternalServerError)));

            Subject.UpdateIfStale();

            _replaced.Should().BeNull();
            Mocker.GetMock<IAnimeIdMappingRepository>().Verify(r => r.ReplaceAll(It.IsAny<IList<AnimeIdMapping>>()), Times.Never());
            Mocker.GetMock<IAnimeIdMappingRepository>().Verify(r => r.Purge(It.IsAny<bool>()), Times.Never());
            Mocker.GetMock<IConfigService>().VerifySet(c => c.AnimeMappingsLastDownload = It.IsAny<DateTime>(), Times.Never());
            Subject.LastUpdateError.Should().NotBeNullOrEmpty();
            ExceptionVerification.ExpectedWarns(1);
        }

        [Test]
        public void should_keep_existing_rows_when_json_is_malformed()
        {
            _fribb = "{ this is not json";

            Subject.UpdateIfStale();

            _replaced.Should().BeNull();
            Subject.LastUpdateError.Should().NotBeNullOrEmpty();
            ExceptionVerification.ExpectedWarns(1);
        }

        [Test]
        public void should_keep_existing_rows_when_xml_is_malformed()
        {
            _animeLists = "<html>rate limited</html>";

            Subject.UpdateIfStale();

            _replaced.Should().BeNull();
            Subject.LastUpdateError.Should().NotBeNullOrEmpty();
            ExceptionVerification.ExpectedWarns(1);
        }

        [Test]
        public void should_clear_last_error_after_successful_update()
        {
            _fribb = "nope";
            Subject.UpdateIfStale();
            Subject.LastUpdateError.Should().NotBeNullOrEmpty();

            _fribb = ReadAllText("Files/Fribb/sample.json");
            Subject.UpdateIfStale();

            Subject.LastUpdateError.Should().BeNull();
            _replaced.Should().NotBeNull();
            ExceptionVerification.ExpectedWarns(1);
        }

        [Test]
        public void should_not_download_when_recent_and_table_filled()
        {
            Mocker.GetMock<IConfigService>().SetupGet(c => c.AnimeMappingsLastDownload).Returns(DateTime.UtcNow.AddHours(-1));

            Subject.UpdateIfStale();

            Mocker.GetMock<IHttpClient>().Verify(c => c.Execute(It.IsAny<HttpRequest>()), Times.Never());
        }

        [Test]
        public void should_find_by_each_external_id()
        {
            var mapping = new AnimeIdMapping { AniDbId = 9541, AniListId = 16498 };
            Mocker.GetMock<IAnimeIdMappingRepository>().Setup(r => r.FindByAniDbId(9541)).Returns(mapping);
            Mocker.GetMock<IAnimeIdMappingRepository>().Setup(r => r.FindByAniListId(16498)).Returns(mapping);
            Mocker.GetMock<IAnimeIdMappingRepository>().Setup(r => r.FindByTvdbId(267440)).Returns(new List<AnimeIdMapping> { mapping });

            Subject.FindByAniDbId(9541).Should().BeSameAs(mapping);
            Subject.FindByAniListId(16498).Should().BeSameAs(mapping);
            Subject.FindByTvdbId(267440).Should().ContainSingle();
        }
    }
}
