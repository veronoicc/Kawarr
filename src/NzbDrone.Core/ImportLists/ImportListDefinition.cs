using System;
using Equ;
using NzbDrone.Core.Languages;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.ThingiProvider;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.ImportLists
{
    public class ImportListDefinition : ProviderDefinition, IEquatable<ImportListDefinition>
    {
        private static readonly MemberwiseEqualityComparer<ImportListDefinition> Comparer = MemberwiseEqualityComparer<ImportListDefinition>.ByProperties;

        public bool EnableAutomaticAdd { get; set; }
        public bool SearchForMissingEpisodes { get; set; }
        public MonitorTypes ShouldMonitor { get; set; }
        public NewItemMonitorTypes MonitorNewItems { get; set; }
        public int QualityProfileId { get; set; }
        public Language Language { get; set; }
        public bool SeasonFolder { get; set; }
        public string RootFolderPath { get; set; }
        public TagExistingType TagExisting { get; set; }
        public bool AddFranchise { get; set; }
        public WatchedHandlingType WatchedHandling { get; set; }
        public bool WatchedDryRun { get; set; }
        public bool TreatDroppedAsWatched { get; set; }
        public int EpisodesAhead { get; set; }
        public int WatchedDeleteGraceDays { get; set; }

        [MemberwiseEqualityIgnore]
        public bool TracksCompleted => WatchedHandling != WatchedHandlingType.None;

        [MemberwiseEqualityIgnore]
        public bool TracksDropped => TracksCompleted && TreatDroppedAsWatched;

        public bool CountsAsFinished(ImportListItemInfo item) =>
            item.EntryStatus == ImportListEntryStatus.Completed || (item.EntryStatus == ImportListEntryStatus.Dropped && TreatDroppedAsWatched);

        [MemberwiseEqualityIgnore]
        public override bool Enable => EnableAutomaticAdd;

        [MemberwiseEqualityIgnore]
        public ImportListStatus Status { get; set; }

        [MemberwiseEqualityIgnore]
        public ImportListType ListType { get; set; }

        [MemberwiseEqualityIgnore]
        public TimeSpan MinRefreshInterval { get; set; }

        public bool Equals(ImportListDefinition other)
        {
            return Comparer.Equals(this, other);
        }

        public override bool Equals(object obj)
        {
            return Equals(obj as ImportListDefinition);
        }

        public override int GetHashCode()
        {
            return Comparer.GetHashCode(this);
        }
    }
}
