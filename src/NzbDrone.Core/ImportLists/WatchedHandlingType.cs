namespace NzbDrone.Core.ImportLists
{
    // Order is load-bearing: Min() across lists is the most conservative handling.
    public enum WatchedHandlingType
    {
        None = 0,
        Unmonitor = 1,
        DeleteFiles = 2,
        DeleteFilesAndSeries = 3
    }
}
