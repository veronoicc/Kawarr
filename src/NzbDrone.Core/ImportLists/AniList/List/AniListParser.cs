using System.Collections.Generic;
using System.Linq;
using System.Net;
using NzbDrone.Common.Serializer;
using NzbDrone.Core.ImportLists.Exceptions;
using NzbDrone.Core.MetadataSource.Mappings;
using NzbDrone.Core.Parser.Model;

namespace NzbDrone.Core.ImportLists.AniList.List
{
    public class AniListParser : IParseImportListResponse
    {
        private readonly AniListSettings _settings;
        private readonly IAnimeMappingService _mappings;

        public AniListParser(AniListSettings settings, IAnimeMappingService mappings)
        {
            _settings = settings;
            _mappings = mappings;
        }

        public bool TrackCompleted { get; set; }

        public bool TrackDropped { get; set; }

        public virtual IList<ImportListItemInfo> ParseResponse(ImportListResponse importListResponse)
        {
            return ParseResponse(importListResponse, out _);
        }

        public IList<ImportListItemInfo> ParseResponse(ImportListResponse importListResponse, out PageInfo pageInfo)
        {
            var result = new List<ImportListItemInfo>();

            if (!PreProcess(importListResponse))
            {
                pageInfo = null;
                return result;
            }

            var jsonResponse = STJson.Deserialize<MediaPageResponse>(importListResponse.HttpResponse.ResponseData);

            if (jsonResponse?.Data?.Page?.MediaList == null)
            {
                pageInfo = null;
                return result;
            }

            // Anilist currently does not support filtering this at the query level, they will get filtered out here.
            // Tracked completed/dropped entries ignore the media-status filter.
            var filtered = jsonResponse.Data.Page.MediaList
                .Where(x => IsTracked(x) || ValidateMediaStatus(x.Media));

            foreach (var item in filtered)
            {
                var media = item.Media;

                var entry = new ImportListItemInfo
                {
                    AniListId = media.Id,
                    Title = media.Title.UserPreferred ?? media.Title.UserRomaji,
                    WatchedEpisodes = item.Progress,
                    EntryStatus = GetEntryStatus(item)
                };

                // Entries without an AniDB mapping stay on the list (so list-sync cleaning still matches them) but cannot be added.
                var mapping = _mappings.FindByAniListId(media.Id);

                if (mapping != null)
                {
                    entry.AniDbId = mapping.AniDbId;
                    entry.MalId = mapping.MalId ?? 0;
                }

                result.Add(entry);
            }

            pageInfo = jsonResponse.Data.Page.PageInfo;
            return result;
        }

        private static ImportListEntryStatus GetEntryStatus(MediaList item) => item.Status switch
        {
            MediaListStatus.Completed => ImportListEntryStatus.Completed,
            MediaListStatus.Dropped => ImportListEntryStatus.Dropped,
            _ => ImportListEntryStatus.Active
        };

        private bool IsTracked(MediaList item) => GetEntryStatus(item) switch
        {
            ImportListEntryStatus.Completed => TrackCompleted,
            ImportListEntryStatus.Dropped => TrackDropped,
            _ => false
        };

        private bool ValidateMediaStatus(MediaInfo media)
        {
            if (media.Status == MediaStatus.Finished && _settings.ImportFinished)
            {
                return true;
            }

            if (media.Status == MediaStatus.Releasing && _settings.ImportReleasing)
            {
                return true;
            }

            if (media.Status == MediaStatus.Unreleased && _settings.ImportUnreleased)
            {
                return true;
            }

            if (media.Status == MediaStatus.Cancelled && _settings.ImportCancelled)
            {
                return true;
            }

            if (media.Status == MediaStatus.Hiatus && _settings.ImportHiatus)
            {
                return true;
            }

            return false;
        }

        protected virtual bool PreProcess(ImportListResponse netImportResponse)
        {
            if (netImportResponse.HttpResponse.StatusCode != HttpStatusCode.OK)
            {
                throw new ImportListException(netImportResponse, "Anilist API call resulted in an unexpected StatusCode [{0}]", netImportResponse.HttpResponse.StatusCode);
            }

            if (netImportResponse.HttpResponse.Headers.ContentType != null && !netImportResponse.HttpResponse.Headers.ContentType.Contains("text/json") &&
                netImportResponse.HttpRequest.Headers.Accept != null && netImportResponse.HttpRequest.Headers.Accept.Contains("text/json"))
            {
                throw new ImportListException(netImportResponse, "Anilist API responded with html content. Site is likely blocked or unavailable.");
            }

            return true;
        }
    }
}
