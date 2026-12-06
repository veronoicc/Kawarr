using System.Collections.Generic;
using NLog;
using NzbDrone.Common.Instrumentation;
using NzbDrone.Common.Serializer;
using NzbDrone.Core.MetadataSource.Mappings;
using NzbDrone.Core.Parser.Model;

namespace NzbDrone.Core.ImportLists.MyAnimeList
{
    public class MyAnimeListParser(MyAnimeListSettings settings, IAnimeMappingService mappings) : IParseImportListResponse
    {
        private static readonly Logger Logger = NzbDroneLogger.GetLogger(typeof(MyAnimeListParser));
        private readonly MyAnimeListSettings _settings = settings;
        private readonly IAnimeMappingService _mappings = mappings;

        public bool TrackCompleted { get; init; }

        public bool TrackDropped { get; init; }

        public IList<ImportListItemInfo> ParseResponse(ImportListResponse importListResponse)
        {
            var jsonResponse = Json.Deserialize<MyAnimeListResponse>(importListResponse.Content);
            var series = new List<ImportListItemInfo>();

            foreach (var show in jsonResponse.Animes)
            {
                var entryStatus = show.ListStatus.Status switch
                {
                    "completed" when !show.ListStatus.IsRewatching => ImportListEntryStatus.Completed,
                    "dropped" => ImportListEntryStatus.Dropped,
                    _ => ImportListEntryStatus.Active
                };

                var tracked = (entryStatus == ImportListEntryStatus.Completed && TrackCompleted) ||
                              (entryStatus == ImportListEntryStatus.Dropped && TrackDropped);

                // Entries fetched only because of tracking are not imported unless they count as tracked.
                var configured = (MyAnimeListStatus)_settings.ListStatus;

                if (!tracked && configured != MyAnimeListStatus.All &&
                    MyAnimeListRequestGenerator.StatusMapping.TryGetValue(configured, out var configuredName) &&
                    show.ListStatus.Status != configuredName)
                {
                    continue;
                }

                if (!tracked && show.ListStatus.Score < _settings.MinimumScore)
                {
                    Logger.Debug("Skipping {0} because score is below threshold", show.AnimeListInfo.Title);
                    continue;
                }

                var item = new ImportListItemInfo
                {
                    Title = show.AnimeListInfo.Title,
                    MalId = show.AnimeListInfo.Id,
                    WatchedEpisodes = show.ListStatus.NumEpisodesWatched,
                    EntryStatus = entryStatus
                };

                // Entries without an AniDB mapping stay on the list (so list-sync cleaning still matches them) but cannot be added.
                var mapping = _mappings.FindByMalId(show.AnimeListInfo.Id);

                if (mapping != null)
                {
                    item.AniDbId = mapping.AniDbId;
                    item.AniListId = mapping.AniListId ?? 0;
                }

                series.Add(item);
            }

            return series;
        }
    }
}
