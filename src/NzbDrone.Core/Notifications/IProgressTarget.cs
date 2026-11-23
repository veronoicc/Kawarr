using System;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.Notifications
{
    // A connection that receives watch progress read from a media server (AniList, MyAnimeList, Kitsu).
    public interface IProgressTarget
    {
        // watchedEpisodeNumber: the highest regular episode number that was played; completed: that is the last episode of the entry.
        // Implementations never lower the remote progress and skip entries they have no remote id for; they throw when the remote call fails.
        void UpdateProgress(Series entry, int watchedEpisodeNumber, bool completed);
    }

    // Marks the settings of a progress target connection, which has no event triggers to enable it.
    public interface IProgressTargetSettings
    {
    }

    public static class ProgressRule
    {
        // The progress to write, or null when the remote list is already at least as far along.
        public static (int Progress, bool Completed)? Decide(Series entry, int watchedEpisodeNumber, bool completed, int remoteProgress, bool remoteCompleted)
        {
            var progress = Math.Max(remoteProgress, watchedEpisodeNumber);
            var isCompleted = completed || remoteCompleted || (entry.EpisodeCount > 0 && progress >= entry.EpisodeCount);

            if (progress == remoteProgress && (!isCompleted || remoteCompleted))
            {
                return null;
            }

            return (progress, isCompleted);
        }
    }
}
