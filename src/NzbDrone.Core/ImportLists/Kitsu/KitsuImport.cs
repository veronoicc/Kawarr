using System;
using System.Collections.Generic;
using System.Linq;
using FluentValidation.Results;
using NLog;
using NzbDrone.Common.Extensions;
using NzbDrone.Common.Http;
using NzbDrone.Common.Serializer;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.Localization;
using NzbDrone.Core.MetadataSource.Mappings;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Parser.Model;

namespace NzbDrone.Core.ImportLists.Kitsu
{
    public class KitsuImport : ImportListBase<KitsuSettings>
    {
        private const int PageSize = 20;
        private const string JsonApi = "application/vnd.api+json";

        private static readonly Dictionary<KitsuStatus, string> StatusNames = new()
        {
            { KitsuStatus.Current, "current" },
            { KitsuStatus.Planned, "planned" },
            { KitsuStatus.Completed, "completed" },
            { KitsuStatus.OnHold, "on_hold" },
            { KitsuStatus.Dropped, "dropped" },
        };

        private readonly IHttpClient _httpClient;
        private readonly IAnimeMappingService _mappings;

        public override string Name => "Kitsu";
        public override ImportListType ListType => ImportListType.Other;
        public override TimeSpan MinRefreshInterval => TimeSpan.FromHours(6);

        public KitsuImport(IHttpClient httpClient,
                           IAnimeMappingService mappings,
                           IImportListStatusService importListStatusService,
                           IConfigService configService,
                           IParsingService parsingService,
                           ILocalizationService localizationService,
                           Logger logger)
            : base(importListStatusService, configService, parsingService, localizationService, logger)
        {
            _httpClient = httpClient;
            _mappings = mappings;
        }

        public override ImportListFetchResult Fetch()
        {
            var anyFailure = false;
            var items = new List<ImportListItemInfo>();

            try
            {
                items = GetListItems();
                _importListStatusService.RecordSuccess(Definition.Id);
            }
            catch (Exception ex)
            {
                anyFailure = true;
                _logger.Debug(ex, "Failed to fetch data for list {0} ({1})", Definition.Name, Name);

                _importListStatusService.RecordFailure(Definition.Id);
            }

            return new ImportListFetchResult(CleanupListItems(items), anyFailure);
        }

        public List<ImportListItemInfo> GetListItems()
        {
            var userId = GetUserId();
            var items = new List<ImportListItemInfo>();
            var offset = 0;
            KitsuDocument page;

            do
            {
                page = Get(b =>
                {
                    b.Resource("library-entries");
                    b.AddQueryParam("filter[user_id]", userId);
                    b.AddQueryParam("filter[kind]", "anime");
                    b.AddQueryParam("include", "anime.mappings");
                    b.AddQueryParam("page[limit]", PageSize);
                    b.AddQueryParam("page[offset]", offset);

                    var statuses = Settings.ListStatuses
                        .Where(s => StatusNames.ContainsKey((KitsuStatus)s))
                        .Select(s => StatusNames[(KitsuStatus)s])
                        .ToList();

                    // Tracked completed/dropped entries live in other statuses, so widen an explicit filter.
                    if (statuses.Any())
                    {
                        var definition = (ImportListDefinition)Definition;

                        if (definition.TracksCompleted && !statuses.Contains("completed"))
                        {
                            statuses.Add("completed");
                        }

                        if (definition.TracksDropped && !statuses.Contains("dropped"))
                        {
                            statuses.Add("dropped");
                        }

                        b.AddQueryParam("filter[status]", string.Join(",", statuses));
                    }
                });

                items.AddRange(Map(page));
                offset += PageSize;
            }
            while (page.Links?.Next.IsNotNullOrWhiteSpace() == true && page.Data.Count > 0);

            return items;
        }

        protected override void Test(List<ValidationFailure> failures)
        {
            try
            {
                GetUserId();
            }
            catch (Exception ex)
            {
                _logger.Warn(ex, "Unable to connect to import list");
                failures.Add(new ValidationFailure(nameof(KitsuSettings.Username), _localizationService.GetLocalizedString("ImportListsValidationUnableToConnectException", new Dictionary<string, object> { { "exceptionMessage", ex.Message } })));
            }
        }

        private string GetUserId()
        {
            var users = Get(b =>
            {
                b.Resource("users");
                b.AddQueryParam("filter[slug]", Settings.Username.Trim());
            });

            var user = users.Data.FirstOrDefault() ?? throw new InvalidOperationException($"Kitsu user '{Settings.Username}' was not found");

            return user.Id;
        }

        private KitsuDocument Get(Action<HttpRequestBuilder> configure)
        {
            var builder = new HttpRequestBuilder(Settings.BaseUrl.Trim()).SetHeader("Accept", JsonApi);
            configure(builder);

            var request = builder.Build();
            request.RateLimit = TimeSpan.FromSeconds(1);
            request.RateLimitKey = "kitsu";

            var response = _httpClient.Get(request);

            return Json.Deserialize<KitsuDocument>(response.Content);
        }

        private IEnumerable<ImportListItemInfo> Map(KitsuDocument page)
        {
            var included = page.Included.ToDictionary(r => (r.Type, r.Id), r => r);

            foreach (var entry in page.Data)
            {
                var animeRef = entry.Relationships?.GetValueOrDefault("anime")?.Data.FirstOrDefault();

                if (animeRef == null)
                {
                    continue;
                }

                var attributes = entry.Attributes;
                var entryStatus = (attributes?.Status, attributes?.Reconsuming ?? false) switch
                {
                    ("completed", false) => ImportListEntryStatus.Completed,
                    ("dropped", _) => ImportListEntryStatus.Dropped,
                    _ => ImportListEntryStatus.Active
                };

                // Entries fetched only because of tracking are not imported unless they count as tracked.
                var definition = (ImportListDefinition)Definition;
                var configured = Settings.ListStatuses.Where(s => StatusNames.ContainsKey((KitsuStatus)s)).Select(s => StatusNames[(KitsuStatus)s]).ToList();
                var tracked = (entryStatus == ImportListEntryStatus.Completed && definition.TracksCompleted) ||
                              (entryStatus == ImportListEntryStatus.Dropped && definition.TracksDropped);

                if (!tracked && configured.Any() && !configured.Contains(attributes?.Status))
                {
                    continue;
                }

                included.TryGetValue((animeRef.Type, animeRef.Id), out var anime);

                var item = new ImportListItemInfo
                {
                    Title = anime?.Attributes?.CanonicalTitle ?? $"Kitsu: {animeRef.Id}",
                    WatchedEpisodes = attributes?.Progress ?? 0,
                    EntryStatus = entryStatus
                };

                // The anime's own AniDB mapping wins; the shared mapping table (by Kitsu id) covers anime Kitsu has no AniDB mapping for.
                var aniDbMapping = anime?.Relationships?.GetValueOrDefault("mappings")?.Data
                    .Select(m => included.GetValueOrDefault((m.Type, m.Id)))
                    .FirstOrDefault(m => m?.Attributes?.ExternalSite == "anidb");

                if (aniDbMapping != null && int.TryParse(aniDbMapping.Attributes.ExternalId, out var aniDbId))
                {
                    item.AniDbId = aniDbId;
                }
                else if (int.TryParse(animeRef.Id, out var kitsuId))
                {
                    var mapping = _mappings.FindByKitsuId(kitsuId);

                    if (mapping != null)
                    {
                        item.AniDbId = mapping.AniDbId;
                        item.MalId = mapping.MalId ?? 0;
                        item.AniListId = mapping.AniListId ?? 0;
                    }
                }

                yield return item;
            }
        }
    }
}
