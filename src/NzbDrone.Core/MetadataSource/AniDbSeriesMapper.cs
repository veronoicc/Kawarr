using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.Franchises;
using NzbDrone.Core.Languages;
using NzbDrone.Core.MediaCover;
using NzbDrone.Core.MetadataSource.AniDb;
using NzbDrone.Core.MetadataSource.AniList;
using NzbDrone.Core.MetadataSource.Mappings;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.MetadataSource
{
    // Maps AniDB (+ AniList enrichment + id mappings) onto one Series row (an AniDB entry) and its episodes.
    public static class AniDbSeriesMapper
    {
        private const int MalResourceType = 2;
        private const int GenreTagWeight = 400;

        private static readonly Regex UrlBbCodeRegex = new Regex(@"\[url=[^\]]*\]([^\[]*)\[/url\]", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex AniDbLinkRegex = new Regex(@"https?://anidb\.net/\S+ \[([^\]]+)\]", RegexOptions.Compiled);
        private static readonly Regex FractionalNumberRegex = new Regex(@"(?:^|\s)(\d{1,4}\.\d)(?:\s|$)", RegexOptions.Compiled);
        internal static readonly TimeZoneInfo Jst = TimeZoneInfo.FindSystemTimeZoneById("Asia/Tokyo");

        public static (Series Series, List<Episode> Episodes) Map(AniDbAnime anime, AniListMedia aniList, AnimeIdMapping mapping, TitleLanguage pref)
        {
            var series = new Series
            {
                AniDbId = anime.Id,
                Format = MapFormat(anime.Type, aniList?.Format),
                EpisodeCount = anime.EpisodeCount,
                FirstAired = anime.StartDate,
                LastAired = anime.EndDate,
                Year = anime.StartDate?.Year ?? aniList?.StartDate?.Year ?? 0,
                IsAdult = anime.Restricted || (aniList?.IsAdult ?? false),
                Status = MapStatus(anime),
                Overview = CleanOverview(anime.Description),
                Monitored = true
            };

            var titles = anime.Titles.Select(t => new AnimeTitle { Title = CleanText(t.Title), Language = t.Language, Type = t.Type }).ToList();

            ApplyTitles(series, titles, aniList, pref);
            ApplyIds(series, mapping, aniList, anime.Resources);
            ApplyAniList(series, aniList, anime.StartDate);

            if (series.Studios.Count == 0)
            {
                series.Studios = anime.Creators
                                      .Where(c => string.Equals(c.Type, "Animation Work", StringComparison.OrdinalIgnoreCase))
                                      .Select(c => c.Name)
                                      .Distinct()
                                      .ToList();
            }

            series.Genres = anime.Tags
                                 .Where(t => t.Weight >= GenreTagWeight)
                                 .Select(t => CleanText(t.Name))
                                 .Concat(aniList?.Genres ?? new List<string>())
                                 .Distinct(StringComparer.OrdinalIgnoreCase)
                                 .ToList();

            if (anime.Rating.HasValue)
            {
                series.Ratings = new Ratings { Value = Math.Round(anime.Rating.Value, 1) };
            }

            AddImages(series, aniList, anime.Picture);

            series.Runtime = aniList?.Duration ?? anime.Episodes.Where(e => e.Type == (int)AniDbEpisodeType.Regular && e.Length > 0).Select(e => e.Length).FirstOrDefault();

            var schedule = GetSchedule(aniList);
            var episodes = anime.Episodes
                                .Select(e => MapEpisode(e, series, schedule, pref, mapping?.AnimeListsMapping))
                                .Where(e => e != null)
                                .ToList();

            // Last regular episode of an Ended entry: "season" finale when a sequel exists, "series" finale otherwise.
            if (series.Status == SeriesStatusType.Ended)
            {
                var last = episodes.Where(e => e.EpisodeType == AniDbEpisodeType.Regular).OrderByDescending(e => e.EpisodeNumber).FirstOrDefault();

                if (last != null)
                {
                    last.FinaleType = anime.Relations.Any(r => AnimeRelationParser.Parse(r.RawType) == AnimeRelationType.Sequel) ? "season" : "series";
                }
            }

            return (series, episodes);
        }

        // Lightweight lookup result built from the titles dump + id mappings + one batched AniList query; no AniDB fetch.
        public static Series MapSearchResult(int aniDbId, IEnumerable<AniDbTitle> aniDbTitles, AnimeIdMapping mapping, AniListMedia aniList, TitleLanguage pref)
        {
            var series = new Series
            {
                AniDbId = aniDbId,
                Format = MapFormat(null, aniList?.Format),
                EpisodeCount = aniList?.Episodes ?? 0,
                Year = aniList?.StartDate?.Year ?? aniList?.SeasonYear ?? 0,
                Status = aniList?.Status switch
                {
                    "FINISHED" or "CANCELLED" => SeriesStatusType.Ended,
                    "RELEASING" or "HIATUS" => SeriesStatusType.Continuing,
                    "NOT_YET_RELEASED" => SeriesStatusType.Upcoming,
                    _ => SeriesStatusType.Unknown
                },
                Monitored = true
            };

            var titles = aniDbTitles.Select(t => new AnimeTitle { Title = CleanText(t.Title), Language = t.Language, Type = ParseTitleType(t.Type) }).ToList();

            ApplyTitles(series, titles, aniList, pref);
            ApplyIds(series, mapping, aniList, null);
            ApplyAniList(series, aniList, null);
            AddImages(series, aniList, null);

            return series;
        }

        public static AnimeFormat MapFormat(string aniDbType, string aniListFormat)
        {
            var format = aniDbType?.Trim().ToLowerInvariant() switch
            {
                "tv series" => AnimeFormat.TvSeries,
                "ova" => AnimeFormat.Ova,
                "web" => AnimeFormat.Ona,
                "movie" => AnimeFormat.Movie,
                "tv special" => AnimeFormat.TvSpecial,
                "music video" => AnimeFormat.MusicVideo,
                "other" => AnimeFormat.Other,
                _ => AnimeFormat.Unknown
            };

            var fromAniList = aniListFormat?.ToUpperInvariant() switch
            {
                "TV" => AnimeFormat.TvSeries,
                "TV_SHORT" => AnimeFormat.TvShort,
                "MOVIE" => AnimeFormat.Movie,
                "SPECIAL" => AnimeFormat.TvSpecial,
                "OVA" => AnimeFormat.Ova,
                "ONA" => AnimeFormat.Ona,
                "MUSIC" => AnimeFormat.MusicVideo,
                _ => AnimeFormat.Unknown
            };

            // AniList only fills in a missing AniDB type or refines a TV Series into TV_SHORT.
            if (format == AnimeFormat.Unknown || (format == AnimeFormat.TvSeries && fromAniList == AnimeFormat.TvShort))
            {
                return fromAniList == AnimeFormat.Unknown ? format : fromAniList;
            }

            return format;
        }

        // Preferred language first, then the other readable titles; "Episode {epno}" when AniDB has none.
        public static string GetEpisodeDisplayTitle(Episode episode, TitleLanguage pref)
        {
            var ordered = pref switch
            {
                TitleLanguage.Native => new[] { episode.TitleNative, episode.TitleEnglish, episode.TitleRomaji },
                TitleLanguage.English => new[] { episode.TitleEnglish, episode.TitleRomaji },
                _ => new[] { episode.TitleRomaji, episode.TitleEnglish }
            };

            return FirstNotEmpty(ordered) ?? $"Episode {episode.AniDbEpisodeNumber}";
        }

        // MainTitleOverride wins; otherwise the preferred language with Romaji as the guaranteed fallback.
        public static string GetDisplayTitle(Series series, TitleLanguage pref)
        {
            if (series.MainTitleOverride.IsNotNullOrWhiteSpace())
            {
                return series.MainTitleOverride;
            }

            var preferred = pref switch
            {
                TitleLanguage.English => series.TitleEnglish,
                TitleLanguage.Native => series.TitleNative,
                _ => series.TitleRomaji
            };

            return FirstNotEmpty(preferred, series.TitleRomaji, series.TitleEnglish, series.TitleNative, series.Titles.FirstOrDefault()?.Title)
                   ?? $"AniDB {series.AniDbId}";
        }

        // AniDB stores apostrophes as backticks in every text field.
        public static string CleanText(string text)
        {
            return text?.Replace('`', '\'');
        }

        private static void ApplyTitles(Series series, List<AnimeTitle> titles, AniListMedia aniList, TitleLanguage pref)
        {
            series.TitleRomaji = titles.FirstOrDefault(t => t.Type == AnimeTitleType.Main && t.Language == "x-jat")?.Title
                                 ?? titles.FirstOrDefault(t => t.Type == AnimeTitleType.Main)?.Title
                                 ?? aniList?.Title?.Romaji;
            series.TitleEnglish = titles.FirstOrDefault(t => t.Type == AnimeTitleType.Official && t.Language == "en")?.Title
                                  ?? aniList?.Title?.English;
            series.TitleNative = titles.FirstOrDefault(t => t.Type == AnimeTitleType.Official && t.Language == "ja")?.Title
                                 ?? aniList?.Title?.Native;

            var all = new List<AnimeTitle>(titles);

            foreach (var synonym in aniList?.Synonyms ?? new List<string>())
            {
                if (synonym.IsNotNullOrWhiteSpace() && all.None(t => t.Title == synonym))
                {
                    all.Add(new AnimeTitle { Title = synonym, Language = "x-unk", Type = AnimeTitleType.Synonym });
                }
            }

            series.Titles = all;
            series.Title = GetDisplayTitle(series, pref);
            series.CleanTitle = series.Title.CleanSeriesTitle();
            series.OriginalTitle = series.TitleNative;
            series.CleanOriginalTitle = series.TitleNative.IsNotNullOrWhiteSpace() ? series.TitleNative.CleanSeriesTitle() : null;
            series.SortTitle = SeriesTitleNormalizer.Normalize(series.Title, series.TvdbId);
            series.TitleSlug = $"{series.Title.ToUrlSlug()}-{series.AniDbId}".Trim('-');
        }

        private static void ApplyIds(Series series, AnimeIdMapping mapping, AniListMedia aniList, Dictionary<int, List<string>> resources)
        {
            series.TvdbId = mapping?.TvdbId ?? 0;
            series.TmdbId = mapping?.TmdbTvId ?? mapping?.TmdbMovieId ?? 0;
            series.ImdbId = mapping?.ImdbId;

            // Fribb first, then AniList's idMal, then the AniDB MAL resource (type 2).
            var malId = mapping?.MalId ?? aniList?.IdMal;

            if (malId == null && resources != null && resources.TryGetValue(MalResourceType, out var mal) &&
                int.TryParse(mal.FirstOrDefault(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
            {
                malId = parsed;
            }

            series.MalIds = malId.HasValue ? new HashSet<int> { malId.Value } : new HashSet<int>();

            var aniListId = mapping?.AniListId ?? aniList?.Id;
            series.AniListIds = aniListId.HasValue ? new HashSet<int> { aniListId.Value } : new HashSet<int>();

            series.OriginalLanguage = Language.Japanese;
            series.Seasons = new List<Season>
            {
                new Season { SeasonNumber = AniDbEpisodeNumbering.OtherSeason, Monitored = false },
                new Season { SeasonNumber = AniDbEpisodeNumbering.RegularSeason, Monitored = true }
            };
        }

        private static void ApplyAniList(Series series, AniListMedia aniList, DateTime? aniDbStart)
        {
            var season = Enum.TryParse<AnimeSeason>(aniList?.Season, true, out var parsedSeason) && parsedSeason != AnimeSeason.Unknown
                ? parsedSeason
                : SeasonFromMonth(aniDbStart?.Month ?? aniList?.StartDate?.Month);

            series.AnimeSeason = season;
            series.SeasonYear = aniList?.SeasonYear ?? aniDbStart?.Year ?? aniList?.StartDate?.Year;
            series.SourceMaterial = aniList?.Source;
            series.IsAdult |= aniList?.IsAdult ?? false;

            series.Studios = (aniList?.Studios?.Edges ?? new List<AniListStudioEdge>())
                             .Where(e => e.IsMain && e.Node?.Name != null)
                             .Select(e => e.Node.Name)
                             .Concat((aniList?.Studios?.Nodes ?? new List<AniListStudio>()).Select(n => n.Name))
                             .Where(n => n.IsNotNullOrWhiteSpace())
                             .Distinct()
                             .ToList();

            var latest = GetSchedule(aniList).OrderByDescending(n => n.AiringAt).FirstOrDefault();

            if (latest != null)
            {
                var jst = TimeZoneInfo.ConvertTimeFromUtc(DateTimeOffset.FromUnixTimeSeconds(latest.AiringAt).UtcDateTime, Jst);

                series.BroadcastDay = jst.DayOfWeek;
                series.BroadcastTimeJst = jst.ToString("HH:mm", CultureInfo.InvariantCulture);
            }
        }

        private static void AddImages(Series series, AniListMedia aniList, string anidbPicture)
        {
            var poster = aniList?.CoverImage?.ExtraLarge ?? aniList?.CoverImage?.Large;

            if (poster.IsNullOrWhiteSpace() && anidbPicture.IsNotNullOrWhiteSpace())
            {
                poster = $"https://cdn-eu.anidb.net/images/main/{anidbPicture}";
            }

            if (poster.IsNotNullOrWhiteSpace())
            {
                series.Images.Add(new MediaCover.MediaCover(MediaCoverTypes.Poster, poster));
            }

            if (aniList?.BannerImage.IsNotNullOrWhiteSpace() == true)
            {
                series.Images.Add(new MediaCover.MediaCover(MediaCoverTypes.Banner, aniList.BannerImage));
            }
        }

        private static Episode MapEpisode(AniDbEpisode source, Series series, List<AniListNextAiring> schedule, TitleLanguage pref, AnimeListsEntry numbering)
        {
            if (source.EpNo.IsNullOrWhiteSpace() || !source.EpNo.Any(char.IsDigit))
            {
                return null;
            }

            var (season, number) = AniDbEpisodeNumbering.FromEpNo(source.EpNo, source.Type);
            var type = Enum.IsDefined(typeof(AniDbEpisodeType), source.Type) ? (AniDbEpisodeType)source.Type : AniDbEpisodeType.Other;

            var romaji = CleanText(source.Titles.GetValueOrDefault("x-jat"));
            var english = CleanText(source.Titles.GetValueOrDefault("en"));
            var native = CleanText(source.Titles.GetValueOrDefault("ja"));

            var episode = new Episode
            {
                AniDbEpisodeId = source.Id,
                EpisodeType = type,
                AniDbEpisodeNumber = source.EpNo,
                SeasonNumber = season,
                EpisodeNumber = number,
                TitleRomaji = romaji,
                TitleEnglish = english,
                TitleNative = native,
                Overview = CleanOverview(source.Summary),
                Runtime = source.Length,
                AbsoluteEpisodeNumber = type == AniDbEpisodeType.Regular ? number : null
            };

            (episode.TvdbSeasonNumber, episode.TvdbEpisodeNumber) = AnimeListsEpisodeMapper.MapToTvdb(numbering, season, number);
            (episode.TmdbSeasonNumber, episode.TmdbEpisodeNumber) = AnimeListsEpisodeMapper.MapToTmdb(numbering, season, number);

            episode.Title = GetEpisodeDisplayTitle(episode, pref);

            if (source.Rating.HasValue)
            {
                episode.Ratings = new Ratings { Value = Math.Round(source.Rating.Value, 1) };
            }

            if (type == AniDbEpisodeType.Special)
            {
                var match = FractionalNumberRegex.Match(english ?? string.Empty);

                if (!match.Success)
                {
                    match = FractionalNumberRegex.Match(romaji ?? string.Empty);
                }

                if (match.Success)
                {
                    episode.FractionalNumber = decimal.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
                }
            }

            var airDateUtc = GetAirDateUtc(source, type, number, series, schedule);

            if (airDateUtc.HasValue)
            {
                episode.AirDateUtc = airDateUtc;
                episode.AirDate = TimeZoneInfo.ConvertTimeFromUtc(airDateUtc.Value, Jst).ToString(Episode.AIR_DATE_FORMAT, CultureInfo.InvariantCulture);
            }

            return episode;
        }

        // AniList's exact airing timestamp wins for regular episodes; otherwise the AniDB date at the broadcast time (or midnight) in JST.
        private static DateTime? GetAirDateUtc(AniDbEpisode source, AniDbEpisodeType type, int number, Series series, List<AniListNextAiring> schedule)
        {
            if (type == AniDbEpisodeType.Regular)
            {
                var node = schedule.FirstOrDefault(n => n.Episode == number);

                if (node != null)
                {
                    return DateTimeOffset.FromUnixTimeSeconds(node.AiringAt).UtcDateTime;
                }
            }

            if (!source.AirDate.HasValue)
            {
                return null;
            }

            var time = TimeSpan.Zero;

            if (series.BroadcastTimeJst.IsNotNullOrWhiteSpace() && TimeSpan.TryParseExact(series.BroadcastTimeJst, @"hh\:mm", CultureInfo.InvariantCulture, out var parsed))
            {
                time = parsed;
            }

            var local = DateTime.SpecifyKind(source.AirDate.Value.Date + time, DateTimeKind.Unspecified);

            return TimeZoneInfo.ConvertTimeToUtc(local, Jst);
        }

        private static List<AniListNextAiring> GetSchedule(AniListMedia aniList)
        {
            var nodes = new List<AniListNextAiring>(aniList?.AiringSchedule?.Nodes ?? new List<AniListNextAiring>());

            if (aniList?.NextAiringEpisode != null)
            {
                nodes.Add(aniList.NextAiringEpisode);
            }

            return nodes;
        }

        private static SeriesStatusType MapStatus(AniDbAnime anime)
        {
            var now = DateTime.UtcNow;

            if (!anime.StartDate.HasValue || anime.StartDate.Value > now)
            {
                return SeriesStatusType.Upcoming;
            }

            return anime.EndDate.HasValue && anime.EndDate.Value < now ? SeriesStatusType.Ended : SeriesStatusType.Continuing;
        }

        private static AnimeSeason SeasonFromMonth(int? month)
        {
            return month switch
            {
                >= 1 and <= 3 => AnimeSeason.Winter,
                >= 4 and <= 6 => AnimeSeason.Spring,
                >= 7 and <= 9 => AnimeSeason.Summer,
                >= 10 and <= 12 => AnimeSeason.Fall,
                _ => AnimeSeason.Unknown
            };
        }

        private static AnimeTitleType ParseTitleType(string type)
        {
            return type?.ToLowerInvariant() switch
            {
                "main" => AnimeTitleType.Main,
                "official" => AnimeTitleType.Official,
                "short" => AnimeTitleType.Short,
                "card" => AnimeTitleType.Card,
                "kana" => AnimeTitleType.Kana,
                _ => AnimeTitleType.Synonym
            };
        }

        private static string CleanOverview(string text)
        {
            return text == null ? null : AniDbLinkRegex.Replace(UrlBbCodeRegex.Replace(CleanText(text), "$1"), "$1");
        }

        private static string FirstNotEmpty(params string[] values)
        {
            return values.FirstOrDefault(v => v.IsNotNullOrWhiteSpace());
        }
    }
}
