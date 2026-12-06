using System;
using NzbDrone.Core.ImportLists;
using NzbDrone.Core.Languages;
using NzbDrone.Core.Tv;

namespace Kawarr.Api.V3.ImportLists
{
    public class ImportListResource : ProviderResource<ImportListResource>
    {
        public bool EnableAutomaticAdd { get; set; }
        public bool SearchForMissingEpisodes { get; set; }
        public MonitorTypes ShouldMonitor { get; set; }
        public NewItemMonitorTypes MonitorNewItems { get; set; }
        public string RootFolderPath { get; set; }
        public int QualityProfileId { get; set; }
        public string SeriesType => "anime";
        public Language Language { get; set; }
        public bool SeasonFolder { get; set; }
        public ImportListType ListType { get; set; }
        public int ListOrder { get; set; }
        public TimeSpan MinRefreshInterval { get; set; }
        public TagExistingType TagExisting { get; set; }
        public bool AddFranchise { get; set; }
        public WatchedHandlingType WatchedHandling { get; set; }
        public bool WatchedDryRun { get; set; }
        public bool TreatDroppedAsWatched { get; set; }
        public int EpisodesAhead { get; set; }
        public int WatchedDeleteGraceDays { get; set; }
    }

    public class ImportListResourceMapper : ProviderResourceMapper<ImportListResource, ImportListDefinition>
    {
        public override ImportListResource ToResource(ImportListDefinition definition)
        {
            if (definition == null)
            {
                return null;
            }

            var resource = base.ToResource(definition);

            resource.EnableAutomaticAdd = definition.EnableAutomaticAdd;
            resource.SearchForMissingEpisodes = definition.SearchForMissingEpisodes;
            resource.ShouldMonitor = definition.ShouldMonitor;
            resource.MonitorNewItems = definition.MonitorNewItems;
            resource.RootFolderPath = definition.RootFolderPath;
            resource.QualityProfileId = definition.QualityProfileId;
            resource.Language = definition.Language;
            resource.SeasonFolder = definition.SeasonFolder;
            resource.ListType = definition.ListType;
            resource.ListOrder = (int)definition.ListType;
            resource.MinRefreshInterval = definition.MinRefreshInterval;
            resource.TagExisting = definition.TagExisting;
            resource.AddFranchise = definition.AddFranchise;
            resource.WatchedHandling = definition.WatchedHandling;
            resource.WatchedDryRun = definition.WatchedDryRun;
            resource.TreatDroppedAsWatched = definition.TreatDroppedAsWatched;
            resource.EpisodesAhead = definition.EpisodesAhead;
            resource.WatchedDeleteGraceDays = definition.WatchedDeleteGraceDays;

            return resource;
        }

        public override ImportListDefinition ToModel(ImportListResource resource, ImportListDefinition existingDefinition)
        {
            if (resource == null)
            {
                return null;
            }

            var definition = base.ToModel(resource, existingDefinition);

            definition.EnableAutomaticAdd = resource.EnableAutomaticAdd;
            definition.SearchForMissingEpisodes = resource.SearchForMissingEpisodes;
            definition.ShouldMonitor = resource.ShouldMonitor;
            definition.MonitorNewItems = resource.MonitorNewItems;
            definition.RootFolderPath = resource.RootFolderPath;
            definition.QualityProfileId = resource.QualityProfileId;
            definition.Language = resource.Language ?? Language.English;
            definition.SeasonFolder = resource.SeasonFolder;
            definition.ListType = resource.ListType;
            definition.MinRefreshInterval = resource.MinRefreshInterval;
            definition.TagExisting = resource.TagExisting;
            definition.AddFranchise = resource.AddFranchise;
            definition.WatchedHandling = resource.WatchedHandling;
            definition.WatchedDryRun = resource.WatchedDryRun;
            definition.TreatDroppedAsWatched = resource.TreatDroppedAsWatched;
            definition.EpisodesAhead = resource.EpisodesAhead;
            definition.WatchedDeleteGraceDays = resource.WatchedDeleteGraceDays;

            return definition;
        }
    }
}
