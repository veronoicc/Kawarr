using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Common.Serializer;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.MediaCover;
using NzbDrone.Core.MetadataSource;
using NzbDrone.Core.MetadataSource.AniDb;
using NzbDrone.Core.MetadataSource.AniList;
using NzbDrone.Core.MetadataSource.Mappings;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.Test.MetadataSource
{
    [TestFixture]
    public class AniDbSeriesMapperFixture : CoreTest
    {
        private AniDbAnime _snk;
        private AniListMedia _snkAniList;
        private AnimeIdMapping _snkMapping;

        [SetUp]
        public void Setup()
        {
            _snk = AniDbAnimeParser.Parse(ReadAllText("Files/AniDb/9541.xml"));

            var media = JsonNode.Parse(ReadAllText("Files/AniList/media-16498.json"))["data"]["Media"].ToJsonString();
            _snkAniList = Json.Deserialize<AniListMedia>(media);

            _snkMapping = new AnimeIdMapping { AniDbId = 9541, AniListId = 16498, MalId = 16498, TvdbId = 133391, ImdbId = "tt1712127" };
        }

        private (Series Series, List<Episode> Episodes) MapSnk(TitleLanguage pref = TitleLanguage.Romaji)
        {
            return AniDbSeriesMapper.Map(_snk, _snkAniList, _snkMapping, pref);
        }

        [Test]
        public void should_map_snk_to_entry_with_25_regular_episodes()
        {
            var (series, episodes) = MapSnk();

            series.AniDbId.Should().Be(9541);
            series.Format.Should().Be(AnimeFormat.TvSeries);
            series.Status.Should().Be(SeriesStatusType.Ended);
            series.Year.Should().Be(2013);
            series.EpisodeCount.Should().Be(25);
            series.Seasons.Select(s => s.SeasonNumber).Should().BeEquivalentTo(new[] { 0, 1 });

            var regular = episodes.Where(e => e.EpisodeType == AniDbEpisodeType.Regular).ToList();
            regular.Should().HaveCount(25);
            regular.Should().OnlyContain(e => e.SeasonNumber == 1);
            regular.Select(e => e.EpisodeNumber).Should().BeEquivalentTo(Enumerable.Range(1, 25));

            var special = episodes.Single(e => e.AniDbEpisodeNumber == "S1");
            special.SeasonNumber.Should().Be(0);
            special.EpisodeNumber.Should().Be(1);
            special.EpisodeType.Should().Be(AniDbEpisodeType.Special);
            special.AniDbEpisodeId.Should().Be(151521);

            var credit = episodes.Single(e => e.AniDbEpisodeNumber == "C2");
            credit.SeasonNumber.Should().Be(0);
            credit.EpisodeNumber.Should().Be(102);
            credit.EpisodeType.Should().Be(AniDbEpisodeType.Credit);

            episodes.Select(e => e.AniDbEpisodeId).Should().OnlyHaveUniqueItems();
        }

        [Test]
        public void should_round_rating_to_one_decimal()
        {
            _snk.Rating = 5.44m;

            var (series, _) = MapSnk();

            series.Ratings.Value.Should().Be(5.4m);
        }

        [Test]
        public void should_set_ids_from_mapping_and_anilist()
        {
            var (series, _) = MapSnk();

            series.TvdbId.Should().Be(133391);
            series.ImdbId.Should().Be("tt1712127");
            series.MalIds.Should().BeEquivalentTo(new[] { 16498 });
            series.AniListIds.Should().BeEquivalentTo(new[] { 16498 });
        }

        [Test]
        public void should_use_mal_resource_when_mapping_lacks_mal_id()
        {
            _snkMapping.MalId = null;

            var (series, _) = MapSnk();

            series.MalIds.Should().BeEquivalentTo(new[] { 16498 });
        }

        [Test]
        public void should_map_anilist_fields()
        {
            var (series, _) = MapSnk();

            series.AnimeSeason.Should().Be(AnimeSeason.Spring);
            series.SeasonYear.Should().Be(2013);
            series.SourceMaterial.Should().Be("MANGA");
            series.IsAdult.Should().BeFalse();
            series.Studios.Should().Equal("WIT STUDIO");
            series.Runtime.Should().Be(24);
            series.Images.Should().Contain(i => i.CoverType == MediaCoverTypes.Poster && i.RemoteUrl.Contains("bx16498"));
            series.Images.Should().Contain(i => i.CoverType == MediaCoverTypes.Banner && i.RemoteUrl.Contains("16498-8jpFCOcDmneX"));
            series.Titles.Should().Contain(t => t.Title == "Ataque de Titãs" && t.Type == AnimeTitleType.Synonym && t.Language == "x-unk");
            series.Titles.Where(t => t.Title == "SnK").Should().ContainSingle();
        }

        [Test]
        public void should_use_anidb_picture_as_poster_when_anilist_missing()
        {
            var (series, _) = AniDbSeriesMapper.Map(_snk, null, null, TitleLanguage.Romaji);

            series.Images.Should().ContainSingle(i => i.CoverType == MediaCoverTypes.Poster && i.RemoteUrl == "https://cdn-eu.anidb.net/images/main/221067.jpg");
            series.TvdbId.Should().Be(0);
            series.TitleRomaji.Should().Be("Shingeki no Kyojin");
        }

        [Test]
        public void should_pick_title_by_language_preference()
        {
            MapSnk(TitleLanguage.Romaji).Series.Title.Should().Be("Shingeki no Kyojin");
            MapSnk(TitleLanguage.English).Series.Title.Should().Be("Attack on Titan");
            MapSnk(TitleLanguage.Native).Series.Title.Should().Be("進撃の巨人 attack on titan");

            var series = MapSnk().Series;
            series.TitleEnglish.Should().Be("Attack on Titan");
            series.TitleNative.Should().Be("進撃の巨人 attack on titan");
        }

        [Test]
        public void should_prefer_main_title_override()
        {
            var (series, _) = MapSnk(TitleLanguage.English);
            series.MainTitleOverride = "Attack on Titan!";

            AniDbSeriesMapper.GetDisplayTitle(series, TitleLanguage.English).Should().Be("Attack on Titan!");
            AniDbSeriesMapper.GetDisplayTitle(series, TitleLanguage.Native).Should().Be("Attack on Titan!");
        }

        [Test]
        public void should_replace_backticks_with_apostrophes()
        {
            var (_, episodes) = MapSnk(TitleLanguage.English);

            var episode = episodes.Single(e => e.SeasonNumber == 1 && e.EpisodeNumber == 14);

            episode.TitleEnglish.Should().Be("Still Can't See: Night Before the Counteroffensive (1)");
            episode.Title.Should().Be("Still Can't See: Night Before the Counteroffensive (1)");

            episodes.Should().NotContain(e => (e.Title != null && e.Title.Contains('`')) || (e.Overview != null && e.Overview.Contains('`')));
        }

        [Test]
        public void should_set_fractional_number_from_title()
        {
            var anime = new AniDbAnime
            {
                Id = 1,
                Type = "TV Series",
                Episodes = new List<AniDbEpisode>
                {
                    new AniDbEpisode { Id = 1, Type = 1, EpNo = "12", Titles = { ["en"] = "Finale" } },
                    new AniDbEpisode { Id = 2, Type = 2, EpNo = "S1", Titles = { ["en"] = "Episode 12.5" } }
                }
            };

            var (_, episodes) = AniDbSeriesMapper.Map(anime, null, null, TitleLanguage.Romaji);

            episodes.Single(e => e.AniDbEpisodeNumber == "S1").FractionalNumber.Should().Be(12.5m);
            episodes.Single(e => e.AniDbEpisodeNumber == "12").FractionalNumber.Should().BeNull();
        }

        [Test]
        public void should_convert_airdate_to_jst()
        {
            _snkAniList.AiringSchedule = new AniListAiringSchedule
            {
                Nodes = new List<AniListNextAiring> { new AniListNextAiring { AiringAt = 1365260400, Episode = 1 } }
            };

            var (series, episodes) = MapSnk();

            series.BroadcastDay.Should().Be(DayOfWeek.Sunday);
            series.BroadcastTimeJst.Should().Be("00:00");

            var first = episodes.Single(e => e.SeasonNumber == 1 && e.EpisodeNumber == 1);
            first.AirDateUtc.Should().Be(new DateTime(2013, 4, 6, 15, 0, 0, DateTimeKind.Utc));
            first.AirDate.Should().Be("2013-04-07");
        }

        [Test]
        public void should_fall_back_to_anidb_airdate_at_midnight_jst()
        {
            var (_, episodes) = AniDbSeriesMapper.Map(_snk, null, null, TitleLanguage.Romaji);

            // AniDB 2013-04-21 00:00 JST = 2013-04-20 15:00 UTC
            var third = episodes.Single(e => e.SeasonNumber == 1 && e.EpisodeNumber == 3);
            third.AirDateUtc.Should().Be(new DateTime(2013, 4, 20, 15, 0, 0, DateTimeKind.Utc));
            third.AirDate.Should().Be("2013-04-21");
        }

        [Test]
        public void should_map_movie_format()
        {
            var movie = AniDbAnimeParser.Parse(ReadAllText("Files/AniDb/15113.xml"));

            var (series, _) = AniDbSeriesMapper.Map(movie, null, null, TitleLanguage.Romaji);

            series.Format.Should().Be(AnimeFormat.Movie);
        }

        [Test]
        public void should_refine_tv_short_from_anilist()
        {
            _snkAniList.Format = "TV_SHORT";

            MapSnk().Series.Format.Should().Be(AnimeFormat.TvShort);
        }

        [Test]
        public void should_set_status_upcoming_without_start_date_and_continuing_while_airing()
        {
            var anime = new AniDbAnime { Id = 2, Type = "TV Series" };

            AniDbSeriesMapper.Map(anime, null, null, TitleLanguage.Romaji).Series.Status.Should().Be(SeriesStatusType.Upcoming);

            anime.StartDate = DateTime.UtcNow.AddDays(-30);
            AniDbSeriesMapper.Map(anime, null, null, TitleLanguage.Romaji).Series.Status.Should().Be(SeriesStatusType.Continuing);

            anime.StartDate = DateTime.UtcNow.AddDays(30);
            AniDbSeriesMapper.Map(anime, null, null, TitleLanguage.Romaji).Series.Status.Should().Be(SeriesStatusType.Upcoming);
        }

        [Test]
        public void should_strip_url_bbcode_from_overview()
        {
            var anime = new AniDbAnime { Id = 3, Type = "OVA", Description = "See [url=https://anidb.net/ch1]Kirino[/url] go." };

            AniDbSeriesMapper.Map(anime, null, null, TitleLanguage.Romaji).Series.Overview.Should().Be("See Kirino go.");
        }

        [Test]
        public void should_union_high_weight_tags_with_anilist_genres()
        {
            var anime = new AniDbAnime
            {
                Id = 4,
                Type = "TV Series",
                Tags = new List<AniDbTag>
                {
                    new AniDbTag { Id = 1, Name = "comedy", Weight = 600 },
                    new AniDbTag { Id = 2, Name = "obscure", Weight = 100 }
                }
            };

            var media = new AniListMedia { Id = 1, Genres = new List<string> { "Comedy", "Romance" } };

            var (series, _) = AniDbSeriesMapper.Map(anime, media, null, TitleLanguage.Romaji);

            series.Genres.Should().BeEquivalentTo(new[] { "comedy", "Romance" });
        }

        [TestCase("FINISHED", SeriesStatusType.Ended)]
        [TestCase("CANCELLED", SeriesStatusType.Ended)]
        [TestCase("RELEASING", SeriesStatusType.Continuing)]
        [TestCase("HIATUS", SeriesStatusType.Continuing)]
        [TestCase("NOT_YET_RELEASED", SeriesStatusType.Upcoming)]
        [TestCase("SOMETHING_NEW", SeriesStatusType.Unknown)]
        [TestCase(null, SeriesStatusType.Unknown)]
        public void should_map_search_result_status_from_anilist(string status, SeriesStatusType expected)
        {
            var media = new AniListMedia { Id = 1, Status = status };

            var series = AniDbSeriesMapper.MapSearchResult(1, new List<AniDbTitle>(), null, media, TitleLanguage.Romaji);

            series.Status.Should().Be(expected);
        }

        [Test]
        public void should_map_search_result_status_unknown_without_anilist()
        {
            var series = AniDbSeriesMapper.MapSearchResult(1, new List<AniDbTitle>(), null, null, TitleLanguage.Romaji);

            series.Status.Should().Be(SeriesStatusType.Unknown);
        }

        [Test]
        public void should_include_tags_at_exactly_weight_400_and_exclude_399()
        {
            var anime = new AniDbAnime
            {
                Id = 5,
                Type = "TV Series",
                Tags = new List<AniDbTag>
                {
                    new AniDbTag { Id = 1, Name = "at-boundary", Weight = 400 },
                    new AniDbTag { Id = 2, Name = "below", Weight = 399 }
                }
            };

            AniDbSeriesMapper.Map(anime, null, null, TitleLanguage.Romaji).Series.Genres.Should().Equal("at-boundary");
        }

        [Test]
        public void should_strip_anidb_inline_links_from_the_real_snk_description()
        {
            var overview = MapSnk().Series.Overview;

            overview.Should().Contain("Teenage boy Eren and his foster sister Mikasa witness something horrific");
            overview.Should().Contain("Eren vows that he will murder every single titan");
            overview.Should().NotContain("anidb.net");
            overview.Should().NotContain("[");
            overview.Should().NotContain("]");
        }

        [Test]
        public void should_flag_series_finale_on_ended_entry_without_sequel()
        {
            _snk.Relations.RemoveAll(r => r.RawType == "Sequel");

            var (_, episodes) = MapSnk();

            episodes.Where(e => e.FinaleType != null).Should().ContainSingle()
                    .Which.Should().Match<Episode>(e => e.EpisodeNumber == 25 && e.SeasonNumber == 1 && e.FinaleType == "series");
        }

        [Test]
        public void should_flag_season_finale_on_ended_entry_with_sequel()
        {
            var (_, episodes) = MapSnk();

            episodes.Where(e => e.FinaleType != null).Should().ContainSingle()
                    .Which.Should().Match<Episode>(e => e.EpisodeNumber == 25 && e.FinaleType == "season");
        }

        [Test]
        public void should_not_flag_finale_on_airing_entry()
        {
            _snk.EndDate = null;

            MapSnk().Episodes.Should().OnlyContain(e => e.FinaleType == null);
        }
    }
}
