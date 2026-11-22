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
        private AniDbAnime _oreimo;
        private AniListMedia _oreimoAniList;
        private AnimeIdMapping _oreimoMapping;

        [SetUp]
        public void Setup()
        {
            _oreimo = AniDbAnimeParser.Parse(ReadAllText("Files/AniDb/7525.xml"));

            var media = JsonNode.Parse(ReadAllText("Files/AniList/media-8769.json"))["data"]["Media"].ToJsonString();
            _oreimoAniList = Json.Deserialize<AniListMedia>(media);

            _oreimoMapping = new AnimeIdMapping { AniDbId = 7525, AniListId = 8769, MalId = 8769, TvdbId = 133391, ImdbId = "tt1712127" };
        }

        private (Series Series, List<Episode> Episodes) MapOreimo(TitleLanguage pref = TitleLanguage.Romaji)
        {
            return AniDbSeriesMapper.Map(_oreimo, _oreimoAniList, _oreimoMapping, pref);
        }

        [Test]
        public void should_map_oreimo_to_entry_with_12_regular_episodes()
        {
            var (series, episodes) = MapOreimo();

            series.AniDbId.Should().Be(7525);
            series.Format.Should().Be(AnimeFormat.TvSeries);
            series.Status.Should().Be(SeriesStatusType.Ended);
            series.Year.Should().Be(2010);
            series.EpisodeCount.Should().Be(12);
            series.Seasons.Select(s => s.SeasonNumber).Should().BeEquivalentTo(new[] { 0, 1 });

            var regular = episodes.Where(e => e.EpisodeType == AniDbEpisodeType.Regular).ToList();
            regular.Should().HaveCount(12);
            regular.Should().OnlyContain(e => e.SeasonNumber == 1);
            regular.Select(e => e.EpisodeNumber).Should().BeEquivalentTo(Enumerable.Range(1, 12));

            var special = episodes.Single(e => e.AniDbEpisodeNumber == "S1");
            special.SeasonNumber.Should().Be(0);
            special.EpisodeNumber.Should().Be(1);
            special.EpisodeType.Should().Be(AniDbEpisodeType.Special);
            special.AniDbEpisodeId.Should().Be(126577);

            var credit = episodes.Single(e => e.AniDbEpisodeNumber == "C2");
            credit.SeasonNumber.Should().Be(0);
            credit.EpisodeNumber.Should().Be(102);
            credit.EpisodeType.Should().Be(AniDbEpisodeType.Credit);

            episodes.Select(e => e.AniDbEpisodeId).Should().OnlyHaveUniqueItems();
        }

        [Test]
        public void should_round_rating_to_one_decimal()
        {
            _oreimo.Rating = 5.44m;

            var (series, _) = MapOreimo();

            series.Ratings.Value.Should().Be(5.4m);
        }

        [Test]
        public void should_set_ids_from_mapping_and_anilist()
        {
            var (series, _) = MapOreimo();

            series.TvdbId.Should().Be(133391);
            series.ImdbId.Should().Be("tt1712127");
            series.MalIds.Should().BeEquivalentTo(new[] { 8769 });
            series.AniListIds.Should().BeEquivalentTo(new[] { 8769 });
        }

        [Test]
        public void should_use_mal_resource_when_mapping_lacks_mal_id()
        {
            _oreimoMapping.MalId = null;

            var (series, _) = MapOreimo();

            series.MalIds.Should().BeEquivalentTo(new[] { 8769 });
        }

        [Test]
        public void should_map_anilist_fields()
        {
            var (series, _) = MapOreimo();

            series.AnimeSeason.Should().Be(AnimeSeason.Fall);
            series.SeasonYear.Should().Be(2010);
            series.SourceMaterial.Should().Be("LIGHT_NOVEL");
            series.IsAdult.Should().BeFalse();
            series.Studios.Should().Equal("AIC Build");
            series.Runtime.Should().Be(24);
            series.Images.Should().Contain(i => i.CoverType == MediaCoverTypes.Poster && i.RemoteUrl.Contains("bx8769"));
            series.Images.Should().Contain(i => i.CoverType == MediaCoverTypes.Banner && i.RemoteUrl.Contains("8769-90oItpkRYWOl"));
            series.Titles.Should().Contain(t => t.Title == "น้องสาวของผมไม่น่ารักขนาดนั้นหรอก" && t.Type == AnimeTitleType.Synonym && t.Language == "x-unk");
            series.Titles.Where(t => t.Title == "My Little Sister Can't Be This Cute").Should().ContainSingle();
        }

        [Test]
        public void should_use_anidb_picture_as_poster_when_anilist_missing()
        {
            var (series, _) = AniDbSeriesMapper.Map(_oreimo, null, null, TitleLanguage.Romaji);

            series.Images.Should().ContainSingle(i => i.CoverType == MediaCoverTypes.Poster && i.RemoteUrl == "https://cdn-eu.anidb.net/images/main/221835.jpg");
            series.TvdbId.Should().Be(0);
            series.TitleRomaji.Should().Be("Ore no Imouto ga Konna ni Kawaii Wake ga Nai");
        }

        [Test]
        public void should_pick_title_by_language_preference()
        {
            MapOreimo(TitleLanguage.Romaji).Series.Title.Should().Be("Ore no Imouto ga Konna ni Kawaii Wake ga Nai");
            MapOreimo(TitleLanguage.English).Series.Title.Should().Be("Oreimo");
            MapOreimo(TitleLanguage.Native).Series.Title.Should().Be("俺の妹がこんなに可愛いわけがない");

            var series = MapOreimo().Series;
            series.TitleEnglish.Should().Be("Oreimo");
            series.TitleNative.Should().Be("俺の妹がこんなに可愛いわけがない");
        }

        [Test]
        public void should_prefer_main_title_override()
        {
            var (series, _) = MapOreimo(TitleLanguage.English);
            series.MainTitleOverride = "Oreimo!";

            AniDbSeriesMapper.GetDisplayTitle(series, TitleLanguage.English).Should().Be("Oreimo!");
            AniDbSeriesMapper.GetDisplayTitle(series, TitleLanguage.Native).Should().Be("Oreimo!");
        }

        [Test]
        public void should_replace_backticks_with_apostrophes()
        {
            var (_, episodes) = MapOreimo(TitleLanguage.English);

            var episode = episodes.Single(e => e.SeasonNumber == 1 && e.EpisodeNumber == 3);

            episode.TitleEnglish.Should().Be("There's No Way My Little Sister Can Be This Cute");
            episode.Title.Should().Be("There's No Way My Little Sister Can Be This Cute");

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
            _oreimoAniList.AiringSchedule = new AniListAiringSchedule
            {
                Nodes = new List<AniListNextAiring> { new AniListNextAiring { AiringAt = 1285945200, Episode = 1 } }
            };

            var (series, episodes) = MapOreimo();

            series.BroadcastDay.Should().Be(DayOfWeek.Saturday);
            series.BroadcastTimeJst.Should().Be("00:00");

            var first = episodes.Single(e => e.SeasonNumber == 1 && e.EpisodeNumber == 1);
            first.AirDateUtc.Should().Be(new DateTime(2010, 10, 1, 15, 0, 0, DateTimeKind.Utc));
            first.AirDate.Should().Be("2010-10-02");
        }

        [Test]
        public void should_fall_back_to_anidb_airdate_at_midnight_jst()
        {
            var (_, episodes) = AniDbSeriesMapper.Map(_oreimo, null, null, TitleLanguage.Romaji);

            // AniDB 2010-10-17 00:00 JST = 2010-10-16 15:00 UTC
            var third = episodes.Single(e => e.SeasonNumber == 1 && e.EpisodeNumber == 3);
            third.AirDateUtc.Should().Be(new DateTime(2010, 10, 16, 15, 0, 0, DateTimeKind.Utc));
            third.AirDate.Should().Be("2010-10-17");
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
            _oreimoAniList.Format = "TV_SHORT";

            MapOreimo().Series.Format.Should().Be(AnimeFormat.TvShort);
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
        public void should_strip_anidb_inline_links_from_the_real_oreimo_description()
        {
            var overview = MapOreimo().Series.Overview;

            overview.Should().Contain("by Fushimi Tsukasa, illustrated by Kanzaki Hiro.");
            overview.Should().Contain("Kousaka Kyousuke, a normal seventeen-year-old");
            overview.Should().Contain("a mahou shoujo anime");
            overview.Should().NotContain("anidb.net");
            overview.Should().NotContain("[");
        }

        [Test]
        public void should_flag_series_finale_on_ended_entry_without_sequel()
        {
            _oreimo.Relations.RemoveAll(r => r.RawType == "Sequel");

            var (_, episodes) = MapOreimo();

            episodes.Where(e => e.FinaleType != null).Should().ContainSingle()
                    .Which.Should().Match<Episode>(e => e.EpisodeNumber == 12 && e.SeasonNumber == 1 && e.FinaleType == "series");
        }

        [Test]
        public void should_flag_season_finale_on_ended_entry_with_sequel()
        {
            var (_, episodes) = MapOreimo();

            episodes.Where(e => e.FinaleType != null).Should().ContainSingle()
                    .Which.Should().Match<Episode>(e => e.EpisodeNumber == 12 && e.FinaleType == "season");
        }

        [Test]
        public void should_not_flag_finale_on_airing_entry()
        {
            _oreimo.EndDate = null;

            MapOreimo().Episodes.Should().OnlyContain(e => e.FinaleType == null);
        }
    }
}
