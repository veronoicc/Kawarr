using NzbDrone.Core.Annotations;

namespace NzbDrone.Core.ImportLists.Kitsu
{
    public enum KitsuStatus
    {
        [FieldOption(label: "All")]
        All = 0,

        [FieldOption(label: "Watching")]
        Current = 1,

        [FieldOption(label: "Plan to Watch")]
        Planned = 2,

        [FieldOption(label: "Completed")]
        Completed = 3,

        [FieldOption(label: "On Hold")]
        OnHold = 4,

        [FieldOption(label: "Dropped")]
        Dropped = 5
    }
}
