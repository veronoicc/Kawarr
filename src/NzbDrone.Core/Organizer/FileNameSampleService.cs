using System.Collections.Generic;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.CustomFormats;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.MediaFiles.MediaInfo;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Qualities;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.Organizer
{
    public interface IFilenameSampleService
    {
        SampleResult GetAnimeSample(NamingConfig nameSpec);
        SampleResult GetAnimeMultiEpisodeSample(NamingConfig nameSpec);
        SampleResult GetAnimeSpecialSample(NamingConfig nameSpec);
        string GetSeriesFolderSample(NamingConfig nameSpec);
        string GetFranchiseFolderSample(NamingConfig nameSpec);
        string GetEntryFolderSample(NamingConfig nameSpec);
        string GetUnmappedFolderSample(NamingConfig nameSpec);
        string GetMovieSample(NamingConfig nameSpec);
        string GetSeasonFolderSample(NamingConfig nameSpec);
        string GetSpecialsFolderSample(NamingConfig nameSpec);
    }

    // Samples render a synthetic Ore no Imouto ga Konna ni Kawaii Wake ga Nai (AniDB 7525): entry and franchise share the title.
    public class FileNameSampleService : IFilenameSampleService
    {
        private readonly IBuildFileNames _buildFileNames;
        private readonly IConfigService _configService;
        private readonly Series _animeSeries;
        private readonly Episode _episode1;
        private readonly List<Episode> _singleEpisode;
        private readonly List<Episode> _multiEpisodes;
        private readonly List<Episode> _specialEpisode;
        private readonly EpisodeFile _animeEpisodeFile;
        private readonly EpisodeFile _animeMultiEpisodeFile;
        private readonly EpisodeFile _animeSpecialEpisodeFile;
        private readonly List<CustomFormat> _customFormats;

        public FileNameSampleService(IBuildFileNames buildFileNames, IConfigService configService)
        {
            _buildFileNames = buildFileNames;
            _configService = configService;

            _animeSeries = new Series
            {
                TitleRomaji = "Ore no Imouto ga Konna ni Kawaii Wake ga Nai",
                TitleEnglish = "Oreimo",
                TitleNative = "俺の妹がこんなに可愛いわけがない",
                AniDbId = 7525,
                Year = 2010,
                TvdbId = 126211,
                TmdbId = 38702,
                Seasons = new List<Season>
                {
                    new Season
                    {
                        SeasonNumber = 1,
                        Title = "Part 1"
                    }
                }
            };

            _episode1 = SampleEpisode(3, 122241, "There's No Way My Little Sister Can Be This Cute", "2010-10-17");

            var episode2 = SampleEpisode(4, 122240, "There's No Way My Little Sister Would Go To Summer Comiket", "2010-10-24");
            var episode3 = SampleEpisode(5, 124582, "There's No Way My Little Sister's Friend Can Be This XX", "2010-10-31");

            _singleEpisode = new List<Episode> { _episode1 };
            _multiEpisodes = new List<Episode> { _episode1, episode2, episode3 };

            // Specials are not mapped to TMDB, so they fall back to AniDB addressing (season 0)
            _specialEpisode = new List<Episode>
            {
                new Episode
                {
                    SeasonNumber = 0,
                    EpisodeNumber = 1,
                    Title = "There's No Way My Little Sister's Life Advice Can End Like This (True Route)",
                    AirDate = "2011-02-22",
                    AniDbEpisodeId = 126577,
                    AniDbEpisodeNumber = "S1",
                    EpisodeType = AniDbEpisodeType.Special
                }
            };

            var mediaInfoAnime = new MediaInfoModel
            {
                VideoFormat = "AVC",
                VideoBitDepth = 10,
                VideoColourPrimaries = "BT.2020",
                VideoTransferCharacteristics = "HLG",
                AudioStreams =
                [
                    new MediaInfoAudioStreamModel
                    {
                        Language = "jpn",
                        Format = "dts",
                        Channels = 6,
                        ChannelPositions = "5.1",
                    }
                ],
                SubtitleStreams =
                [
                    new MediaInfoSubtitleStreamModel { Language = "jpn" },
                    new MediaInfoSubtitleStreamModel { Language = "eng" }
                ],
            };

            _customFormats = new List<CustomFormat>
            {
                new CustomFormat
                {
                    Name = "Surround Sound",
                    IncludeCustomFormatWhenRenaming = true
                },
                new CustomFormat
                {
                    Name = "x264",
                    IncludeCustomFormatWhenRenaming = true
                }
            };

            _animeEpisodeFile = SampleFile("[RlsGroup] Ore no Imouto ga Konna ni Kawaii Wake ga Nai - 03 [1080P]", mediaInfoAnime);
            _animeMultiEpisodeFile = SampleFile("[RlsGroup] Ore no Imouto ga Konna ni Kawaii Wake ga Nai - 03-05 [1080p]", mediaInfoAnime);
            _animeSpecialEpisodeFile = SampleFile("[RlsGroup] Ore no Imouto ga Konna ni Kawaii Wake ga Nai - S1 [1080p]", mediaInfoAnime);
        }

        public SampleResult GetAnimeSample(NamingConfig nameSpec)
        {
            return Sample(_singleEpisode, _animeEpisodeFile, nameSpec);
        }

        public SampleResult GetAnimeMultiEpisodeSample(NamingConfig nameSpec)
        {
            return Sample(_multiEpisodes, _animeMultiEpisodeFile, nameSpec);
        }

        public SampleResult GetAnimeSpecialSample(NamingConfig nameSpec)
        {
            return Sample(_specialEpisode, _animeSpecialEpisodeFile, nameSpec);
        }

        public string GetSeriesFolderSample(NamingConfig nameSpec)
        {
            return _buildFileNames.GetSeriesFolder(SampleSeries(), nameSpec);
        }

        public string GetFranchiseFolderSample(NamingConfig nameSpec)
        {
            return _buildFileNames.GetFranchiseFolder(SampleSeries(), nameSpec);
        }

        public string GetEntryFolderSample(NamingConfig nameSpec)
        {
            return _buildFileNames.GetEntryFolder(SampleSeries(), nameSpec);
        }

        public string GetUnmappedFolderSample(NamingConfig nameSpec)
        {
            return _buildFileNames.GetUnmappedFolder(SampleSeries(), nameSpec);
        }

        public string GetMovieSample(NamingConfig nameSpec)
        {
            return _buildFileNames.GetMovieName(SampleSeries(), nameSpec);
        }

        public string GetSeasonFolderSample(NamingConfig nameSpec)
        {
            return _buildFileNames.GetSeasonFolder(SampleSeries(), _episode1.TmdbSeasonNumber ?? _episode1.SeasonNumber, nameSpec);
        }

        public string GetSpecialsFolderSample(NamingConfig nameSpec)
        {
            return _buildFileNames.GetSeasonFolder(SampleSeries(), 0, nameSpec);
        }

        private static Episode SampleEpisode(int number, int aniDbEpisodeId, string title, string airDate)
        {
            return new Episode
            {
                SeasonNumber = 1,
                EpisodeNumber = number,
                AbsoluteEpisodeNumber = number,
                Title = title,
                AirDate = airDate,
                AniDbEpisodeId = aniDbEpisodeId,
                AniDbEpisodeNumber = number.ToString(),
                EpisodeType = AniDbEpisodeType.Regular,
                TmdbSeasonNumber = 1,
                TmdbEpisodeNumber = number,
                TvdbSeasonNumber = 1,
                TvdbEpisodeNumber = number
            };
        }

        private static EpisodeFile SampleFile(string sceneName, MediaInfoModel mediaInfo)
        {
            return new EpisodeFile
            {
                Quality = new QualityModel(Quality.WEBDL1080p, new Revision(2)),
                RelativePath = sceneName + ".mkv",
                SceneName = sceneName,
                ReleaseGroup = "RlsGrp",
                ReleaseAttributes = ReleaseAttribute.DualAudio | ReleaseAttribute.AssSubs,
                MediaInfo = mediaInfo
            };
        }

        // A fresh copy per call: the service is a singleton and the title follows the TitleLanguage setting.
        private Series SampleSeries()
        {
            return new Series
            {
                Title = _configService.TitleLanguage switch
                {
                    TitleLanguage.English => _animeSeries.TitleEnglish,
                    TitleLanguage.Native => _animeSeries.TitleNative,
                    _ => _animeSeries.TitleRomaji
                },
                TitleRomaji = _animeSeries.TitleRomaji,
                TitleEnglish = _animeSeries.TitleEnglish,
                TitleNative = _animeSeries.TitleNative,
                AniDbId = _animeSeries.AniDbId,
                Year = _animeSeries.Year,
                TvdbId = _animeSeries.TvdbId,
                TmdbId = _animeSeries.TmdbId,
                Seasons = _animeSeries.Seasons
            };
        }

        private SampleResult Sample(List<Episode> episodes, EpisodeFile episodeFile, NamingConfig nameSpec)
        {
            var series = SampleSeries();

            return new SampleResult
            {
                FileName = BuildSample(episodes, series, episodeFile, nameSpec),
                Series = series,
                Episodes = episodes,
                EpisodeFile = episodeFile
            };
        }

        private string BuildSample(List<Episode> episodes, Series series, EpisodeFile episodeFile, NamingConfig nameSpec)
        {
            try
            {
                return _buildFileNames.BuildFileName(episodes, series, episodeFile, "", nameSpec, _customFormats);
            }
            catch (NamingFormatException)
            {
                return string.Empty;
            }
        }
    }
}
