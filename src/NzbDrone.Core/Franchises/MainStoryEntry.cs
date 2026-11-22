namespace NzbDrone.Core.Franchises
{
    // One entry of a franchise's main story chain; SeriesId is null while the entry is not in the library.
    // AbsoluteOffset is the number of episodes of every earlier chain entry.
    public record MainStoryEntry(int AniDbId, int? SeriesId, int EpisodeCount, int AbsoluteOffset);
}
