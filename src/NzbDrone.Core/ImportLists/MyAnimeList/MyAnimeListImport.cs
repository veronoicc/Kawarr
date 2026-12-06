using System;
using System.Collections.Generic;
using FluentValidation.Results;
using NLog;
using NzbDrone.Common.Extensions;
using NzbDrone.Common.Http;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.Localization;
using NzbDrone.Core.MetadataSource.Mappings;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Parser.Model;

namespace NzbDrone.Core.ImportLists.MyAnimeList
{
    public class MyAnimeListImport : HttpImportListBase<MyAnimeListSettings>
    {
        private readonly IAnimeMappingService _animeMappingService;

        public override string Name => "MyAnimeList";
        public override ImportListType ListType => ImportListType.Other;
        public override TimeSpan MinRefreshInterval => TimeSpan.FromHours(6);

        public MyAnimeListImport(IHttpClient httpClient, IImportListStatusService importListStatusService, IConfigService configService, IParsingService parsingService, ILocalizationService localizationService, IAnimeMappingService animeMappingService, Logger logger)
            : base(httpClient, importListStatusService, configService, parsingService, localizationService, logger)
        {
            _animeMappingService = animeMappingService;
        }

        public override ImportListFetchResult Fetch()
        {
            if (_configService.MalClientId.IsNullOrWhiteSpace())
            {
                // No point calling MAL (and recording a list failure) without the client id header.
                _logger.Warn("{0}: MyAnimeList client id is not set, add it under Settings > Metadata Sources", Definition.Name);

                return new ImportListFetchResult(new List<ImportListItemInfo>(), true);
            }

            return FetchItems(g => g.GetListItems());
        }

        public override IParseImportListResponse GetParser()
        {
            var definition = (ImportListDefinition)Definition;

            return new MyAnimeListParser(Settings, _animeMappingService)
            {
                TrackCompleted = definition.TracksCompleted,
                TrackDropped = definition.TracksDropped
            };
        }

        public override IImportListRequestGenerator GetRequestGenerator()
        {
            var definition = (ImportListDefinition)Definition;

            return new MyAnimeListRequestGenerator()
            {
                Settings = Settings,
                ClientId = _configService.MalClientId,
                TrackCompleted = definition.TracksCompleted,
                TrackDropped = definition.TracksDropped
            };
        }

        protected override void Test(List<ValidationFailure> failures)
        {
            if (_configService.MalClientId.IsNullOrWhiteSpace())
            {
                failures.Add(new ValidationFailure(string.Empty, _localizationService.GetLocalizedString("ImportListsMyAnimeListSettingsClientIdMissing")));
                return;
            }

            base.Test(failures);
        }
    }
}
