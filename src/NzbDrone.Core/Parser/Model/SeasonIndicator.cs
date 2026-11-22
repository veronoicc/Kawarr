namespace NzbDrone.Core.Parser.Model
{
    // A season token found in an anime title: Ordinal is the Nth main story entry, IsFinal the last one.
    public record SeasonIndicator(string BaseTitle, int? Ordinal, bool IsFinal);
}
