namespace NzbDrone.Core.ImportLists
{
    public enum ImportListEntryStatus
    {
        // Any other list status (watching, planning, paused, rewatching)
        Active = 0,
        Completed = 1,
        Dropped = 2
    }
}
