using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using NLog;
using NzbDrone.Common;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Extras.Metadata.Consumers.Xbmc;
using NzbDrone.Core.Extras.Metadata.Files;
using NzbDrone.Core.Franchises;
using NzbDrone.Core.MediaCover;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.Organizer;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.Extras.Metadata.Consumers.Kawarr
{
    // Jellyfin/Kodi NFO with AniDB ids. Forked from XbmcMetadata; the output is described in spec section 8.1.
    public class KawarrNfoMetadata : MetadataBase<KawarrNfoSettings>
    {
        private static readonly Regex SeriesImagesRegex = new Regex(@"^(?<type>poster|banner|fanart)\.(?:png|jpg)", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex SeasonImagesRegex = new Regex(@"^season(?<season>\d{2,}|-all|-specials)-(?<type>poster|banner|fanart)\.(?:png|jpg)", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex EpisodeImageRegex = new Regex(@"-thumb\.(?:png|jpg)", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private readonly Logger _logger;
        private readonly IMapCoversToLocal _mediaCoverService;
        private readonly IDetectXbmcNfo _detectNfo;
        private readonly INamingConfigService _namingConfigService;
        private readonly ISeriesRepository _seriesRepository;
        private readonly IEpisodeRepository _episodeRepository;
        private readonly IFranchiseRepository _franchiseRepository;

        public KawarrNfoMetadata(IDetectXbmcNfo detectNfo,
                                 IMapCoversToLocal mediaCoverService,
                                 INamingConfigService namingConfigService,
                                 ISeriesRepository seriesRepository,
                                 IEpisodeRepository episodeRepository,
                                 IFranchiseRepository franchiseRepository,
                                 Logger logger)
        {
            _detectNfo = detectNfo;
            _mediaCoverService = mediaCoverService;
            _namingConfigService = namingConfigService;
            _seriesRepository = seriesRepository;
            _episodeRepository = episodeRepository;
            _franchiseRepository = franchiseRepository;
            _logger = logger;
        }

        public override string Name => "Kawarr NFO (Jellyfin / Kodi)";

        public override string GetFilenameAfterMove(Series series, EpisodeFile episodeFile, MetadataFile metadataFile)
        {
            var episodeFilePath = Path.Combine(series.Path, episodeFile.RelativePath);

            if (metadataFile.Type == MetadataType.EpisodeImage)
            {
                return GetEpisodeImageFilename(episodeFilePath);
            }

            if (metadataFile.Type == MetadataType.EpisodeMetadata)
            {
                return GetEpisodeMetadataFilename(episodeFilePath);
            }

            _logger.Debug("Unknown episode file metadata: {0}", metadataFile.RelativePath);
            return Path.Combine(series.Path, metadataFile.RelativePath);
        }

        public override MetadataFile FindMetadataFile(Series series, string path)
        {
            var filename = Path.GetFileName(path);

            if (filename == null)
            {
                return null;
            }

            var metadata = new MetadataFile
            {
                SeriesId = series.Id,
                Consumer = GetType().Name,
                RelativePath = series.Path.GetRelativePath(path)
            };

            if (SeriesImagesRegex.IsMatch(filename))
            {
                metadata.Type = MetadataType.SeriesImage;
                return metadata;
            }

            var seasonMatch = SeasonImagesRegex.Match(filename);

            if (seasonMatch.Success)
            {
                metadata.Type = MetadataType.SeasonImage;

                var seasonNumberMatch = seasonMatch.Groups["season"].Value;

                if (seasonNumberMatch.Contains("specials"))
                {
                    metadata.SeasonNumber = 0;
                }
                else if (int.TryParse(seasonNumberMatch, out var seasonNumber))
                {
                    metadata.SeasonNumber = seasonNumber;
                }
                else
                {
                    return null;
                }

                return metadata;
            }

            if (EpisodeImageRegex.IsMatch(filename))
            {
                metadata.Type = MetadataType.EpisodeImage;
                return metadata;
            }

            if (filename.Equals("tvshow.nfo", StringComparison.OrdinalIgnoreCase) || filename.Equals("movie.nfo", StringComparison.OrdinalIgnoreCase))
            {
                metadata.Type = MetadataType.SeriesMetadata;
                return metadata;
            }

            var parseResult = Parser.Parser.ParseTitle(filename);

            if (parseResult != null &&
                !parseResult.FullSeason &&
                Path.GetExtension(filename).Equals(".nfo", StringComparison.OrdinalIgnoreCase) &&
                _detectNfo.IsXbmcNfoFile(path))
            {
                metadata.Type = MetadataType.EpisodeMetadata;
                return metadata;
            }

            return null;
        }

        public override MetadataFileResult SeriesMetadata(Series series, SeriesMetadataReason reason)
        {
            var config = _namingConfigService.GetConfig();

            if (series.Format == AnimeFormat.Movie)
            {
                // Movies in the shared franchise folder get <video>.nfo from EpisodeMetadata
                return Settings.MovieMetadata && UsesSeparateMovieFolder(config)
                    ? new MetadataFileResult("movie.nfo", Serialize(MovieElement(series, config)))
                    : null;
            }

            if (!Settings.SeriesMetadata)
            {
                return null;
            }

            // One tvshow.nfo per folder: the lowest-id entry sharing it owns the file
            var entries = FolderEntries(series);

            if (entries[0].Id != series.Id)
            {
                return null;
            }

            _logger.Debug("Generating Series Metadata for: {0}", series.Title);

            var franchise = config.FolderGrouping == FolderGrouping.Franchise && series.FranchiseId > 0 ? _franchiseRepository.Find(series.FranchiseId) : null;
            var main = franchise == null ? series : entries.FirstOrDefault(s => s.AniDbId == franchise.RootAniDbId) ?? series;
            var tvShow = new XElement("tvshow");

            tvShow.Add(new XElement("title", franchise?.Title ?? series.Title));
            tvShow.Add(new XElement("originaltitle", main.TitleNative ?? main.OriginalTitle));
            tvShow.Add(new XElement("sorttitle", main.TitleRomaji ?? main.SortTitle));

            if (main.Ratings != null && main.Ratings.Votes > 0)
            {
                tvShow.Add(new XElement("rating", main.Ratings.Value));
            }

            tvShow.Add(new XElement("plot", main.Overview));

            tvShow.Add(UniqueId("anidb", franchise != null && franchise.RootAniDbId > 0 ? franchise.RootAniDbId : series.AniDbId, true));
            AddExternalIds(tvShow, main, true);

            var episodes = _episodeRepository.GetEpisodesBySeriesIds(entries.Select(s => s.Id).ToList()).ToLookup(e => e.SeriesId);
            var named = new SortedDictionary<int, string>();

            foreach (var entry in entries)
            {
                foreach (var season in episodes[entry.Id].Select(e => FileNameBuilder.GetOutputNumber(e, config).Season).Where(s => s >= 1).Distinct())
                {
                    named.TryAdd(season, entry.Title);
                }
            }

            foreach (var (number, title) in named)
            {
                var namedSeason = new XElement("namedseason", title);
                namedSeason.SetAttributeValue("number", number);
                tvShow.Add(namedSeason);
            }

            if (franchise != null)
            {
                tvShow.Add(new XElement("set", new XElement("name", franchise.Title)));
            }

            foreach (var genre in main.Genres ?? new List<string>())
            {
                tvShow.Add(new XElement("genre", genre));
            }

            tvShow.Add(new XElement("status", main.Status));

            if (main.FirstAired.HasValue)
            {
                tvShow.Add(new XElement("premiered", main.FirstAired.Value.ToString("yyyy-MM-dd")));
            }

            tvShow.Add(new XElement("studio", main.Studios?.FirstOrDefault()));
            AddImages(tvShow, main);

            return new MetadataFileResult("tvshow.nfo", Serialize(tvShow));
        }

        public override MetadataFileResult EpisodeMetadata(Series series, EpisodeFile episodeFile)
        {
            var config = _namingConfigService.GetConfig();

            if (series.Format == AnimeFormat.Movie)
            {
                return Settings.MovieMetadata && !UsesSeparateMovieFolder(config)
                    ? new MetadataFileResult(GetEpisodeMetadataFilename(episodeFile.RelativePath), Serialize(MovieElement(series, config)))
                    : null;
            }

            if (!Settings.EpisodeMetadata)
            {
                return null;
            }

            _logger.Debug("Generating Episode Metadata for: {0}", Path.Combine(series.Path, episodeFile.RelativePath));

            var xws = new XmlWriterSettings
            {
                Encoding = Encoding.UTF8,
                Indent = true,
                ConformanceLevel = ConformanceLevel.Fragment
            };

            using var sw = new Utf8StringWriter();
            using var xw = XmlWriter.Create(sw, xws);

            xw.WriteProcessingInstruction("xml", "version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"");

            foreach (var episode in episodeFile.Episodes.Value)
            {
                var (season, number) = FileNameBuilder.GetOutputNumber(episode, config);
                var details = new XElement("episodedetails");

                details.Add(new XElement("title", episode.Title));
                details.Add(new XElement("season", season));
                details.Add(new XElement("episode", number));

                if (episode.AniDbEpisodeId > 0)
                {
                    details.Add(UniqueId("anidb", episode.AniDbEpisodeId, true));
                }

                details.Add(new XElement("plot", episode.Overview));

                if (episode.AirDate.IsNotNullOrWhiteSpace())
                {
                    details.Add(new XElement("aired", episode.AirDate));
                }

                var runtime = episode.Runtime > 0 ? episode.Runtime : series.Runtime;

                if (runtime > 0)
                {
                    details.Add(new XElement("runtime", runtime));
                }

                if (season == 0)
                {
                    if (episode.AiredBeforeSeasonNumber.HasValue)
                    {
                        details.Add(new XElement("airsbefore_season", episode.AiredBeforeSeasonNumber));
                        details.Add(new XElement("airsbefore_episode", episode.AiredBeforeEpisodeNumber ?? -1));
                    }
                    else if (episode.AiredAfterSeasonNumber.HasValue)
                    {
                        details.Add(new XElement("airsafter_season", episode.AiredAfterSeasonNumber));
                    }
                }

                var image = (episode.Images ?? new List<MediaCover.MediaCover>()).SingleOrDefault(i => i.CoverType == MediaCoverTypes.Screenshot);

                if (image != null && Settings.EpisodeImages)
                {
                    details.Add(new XElement("thumb", image.RemoteUrl));
                }

                details.WriteTo(xw);
            }

            xw.Flush();

            return new MetadataFileResult(GetEpisodeMetadataFilename(episodeFile.RelativePath), sw.ToString().Trim(Environment.NewLine.ToCharArray()));
        }

        public override List<ImageFileResult> SeriesImages(Series series)
        {
            if (!Settings.SeriesImages || !OwnsFolder(series))
            {
                return new List<ImageFileResult>();
            }

            return series.Images.Select(image =>
            {
                var source = _mediaCoverService.GetCoverPath(series.Id, image.CoverType);

                return new ImageFileResult(image.CoverType.ToString().ToLowerInvariant() + Path.GetExtension(source), source);
            }).ToList();
        }

        public override List<ImageFileResult> SeasonImages(Series series, Season season)
        {
            if (!Settings.SeasonImages || !OwnsFolder(series))
            {
                return new List<ImageFileResult>();
            }

            return season.Images.Select(image =>
            {
                var type = image.CoverType.ToString().ToLowerInvariant();
                var filename = season.SeasonNumber == 0 ? $"season-specials-{type}.jpg" : $"season{season.SeasonNumber:00}-{type}.jpg";

                return new ImageFileResult(filename, image.RemoteUrl);
            }).ToList();
        }

        public override List<ImageFileResult> EpisodeImages(Series series, EpisodeFile episodeFile)
        {
            if (!Settings.EpisodeImages)
            {
                return new List<ImageFileResult>();
            }

            try
            {
                var firstEpisode = episodeFile.Episodes.Value.FirstOrDefault();
                var screenshot = firstEpisode?.Images.SingleOrDefault(i => i.CoverType == MediaCoverTypes.Screenshot);

                if (screenshot == null)
                {
                    return new List<ImageFileResult>();
                }

                return new List<ImageFileResult> { new ImageFileResult(GetEpisodeImageFilename(episodeFile.RelativePath), screenshot.RemoteUrl) };
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "Unable to process episode image for file: {0}", Path.Combine(series.Path, episodeFile.RelativePath));

                return new List<ImageFileResult>();
            }
        }

        private XElement MovieElement(Series series, NamingConfig config)
        {
            var movie = new XElement("movie");

            movie.Add(new XElement("title", series.Title));
            movie.Add(new XElement("originaltitle", series.TitleNative ?? series.OriginalTitle));
            movie.Add(new XElement("sorttitle", series.TitleRomaji ?? series.SortTitle));
            movie.Add(new XElement("plot", series.Overview));

            if (series.TmdbId > 0)
            {
                movie.Add(UniqueId("tmdb", series.TmdbId, true));
            }

            if (series.ImdbId.IsNotNullOrWhiteSpace())
            {
                movie.Add(UniqueId("imdb", series.ImdbId, false));
            }

            movie.Add(UniqueId("anidb", series.AniDbId, series.TmdbId <= 0));

            if (series.Runtime > 0)
            {
                movie.Add(new XElement("runtime", series.Runtime));
            }

            if (series.FirstAired.HasValue)
            {
                movie.Add(new XElement("premiered", series.FirstAired.Value.ToString("yyyy-MM-dd")));
            }

            foreach (var genre in series.Genres ?? new List<string>())
            {
                movie.Add(new XElement("genre", genre));
            }

            movie.Add(new XElement("studio", series.Studios?.FirstOrDefault()));

            var franchise = config.FolderGrouping == FolderGrouping.Franchise && series.FranchiseId > 0 ? _franchiseRepository.Find(series.FranchiseId) : null;

            if (franchise != null)
            {
                movie.Add(new XElement("set", new XElement("name", franchise.Title)));
            }

            AddImages(movie, series);

            return movie;
        }

        private static void AddExternalIds(XElement parent, Series series, bool includeTvdb)
        {
            if (series.TmdbId > 0)
            {
                parent.Add(UniqueId("tmdb", series.TmdbId, false));
            }

            if (includeTvdb && series.TvdbId > 0)
            {
                parent.Add(UniqueId("tvdb", series.TvdbId, false));
            }

            if (series.ImdbId.IsNotNullOrWhiteSpace())
            {
                parent.Add(UniqueId("imdb", series.ImdbId, false));
            }

            foreach (var id in series.AniListIds ?? new HashSet<int>())
            {
                parent.Add(UniqueId("anilist", id, false));
            }

            foreach (var id in series.MalIds ?? new HashSet<int>())
            {
                parent.Add(UniqueId("mal", id, false));
            }
        }

        private static void AddImages(XElement parent, Series series)
        {
            foreach (var image in series.Images ?? new List<MediaCover.MediaCover>())
            {
                if (image.RemoteUrl.IsNullOrWhiteSpace())
                {
                    continue;
                }

                switch (image.CoverType)
                {
                    case MediaCoverTypes.Poster:
                        var thumb = new XElement("thumb", image.RemoteUrl);
                        thumb.SetAttributeValue("aspect", "poster");
                        parent.Add(thumb);
                        break;
                    case MediaCoverTypes.Banner:
                    case MediaCoverTypes.Fanart:
                        parent.Add(new XElement("fanart", new XElement("thumb", image.RemoteUrl)));
                        break;
                }
            }
        }

        private static XElement UniqueId(string type, object value, bool isDefault)
        {
            var element = new XElement("uniqueid", value);
            element.SetAttributeValue("type", type);

            if (isDefault)
            {
                element.SetAttributeValue("default", true);
            }

            return element;
        }

        private static string Serialize(XElement root)
        {
            var doc = new XDocument(root) { Declaration = new XDeclaration("1.0", "UTF-8", "yes") };

            using var sw = new Utf8StringWriter();
            using (var xw = XmlWriter.Create(sw, new XmlWriterSettings { Encoding = Encoding.UTF8, Indent = true }))
            {
                doc.Save(xw);
            }

            return sw.ToString();
        }

        // Entries that share the series' folder, lowest id first, the series included. Movies never write the show-level file.
        private List<Series> FolderEntries(Series series)
        {
            var others = series.FranchiseId > 0 ? _seriesRepository.FindByFranchiseId(series.FranchiseId) ?? new List<Series>() : new List<Series>();

            return others.Where(s => s.Id != series.Id && s.Format != AnimeFormat.Movie && s.Path.PathEquals(series.Path))
                         .Concat(new[] { series })
                         .OrderBy(s => s.Id)
                         .ToList();
        }

        private bool OwnsFolder(Series series)
        {
            var config = _namingConfigService.GetConfig();

            return series.Format == AnimeFormat.Movie ? UsesSeparateMovieFolder(config) : FolderEntries(series)[0].Id == series.Id;
        }

        private static bool UsesSeparateMovieFolder(NamingConfig config)
        {
            return config.MovieLayout == MovieLayout.SeparateMovieFolder && config.MovieRootFolder.IsNotNullOrWhiteSpace();
        }

        private static string GetEpisodeMetadataFilename(string episodeFilePath)
        {
            return Path.ChangeExtension(episodeFilePath, "nfo");
        }

        private static string GetEpisodeImageFilename(string episodeFilePath)
        {
            return Path.ChangeExtension(episodeFilePath, "").Trim('.') + "-thumb.jpg";
        }
    }
}
