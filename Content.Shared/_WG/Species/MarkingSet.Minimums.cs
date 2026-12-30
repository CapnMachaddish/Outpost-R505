namespace Content.Shared.Humanoid.Markings;

public sealed partial class MarkingSet
{
    /// <summary>Fewest markings a species that takes any in a category can wear there, whatever its marking points say.</summary>
    private static readonly Dictionary<MarkingCategories, int> MinimumPoints = new()
    {
        { MarkingCategories.Head, 6 },
        { MarkingCategories.HeadTop, 2 },
        { MarkingCategories.HeadSide, 2 },
        { MarkingCategories.Tail, 2 },
    };

    /// <summary>
    /// Raises the points of a fresh set to <see cref="MinimumPoints"/>. A category the species doesn't list stays
    /// unlimited, and one it has closed with 0 stays closed.
    /// </summary>
    private static void RaiseMinimums(Dictionary<MarkingCategories, MarkingPoints> points)
    {
        foreach (var (category, minimum) in MinimumPoints)
        {
            if (points.TryGetValue(category, out var limit) && limit.Points > 0)
                limit.Points = Math.Max(limit.Points, minimum);
        }
    }

    /// <summary>
    /// Whether a raised category already has a marking of the character's own. Its spare point is for a second one, not
    /// for the species' default beside it.
    /// </summary>
    private bool HasOwnMarking(MarkingCategories category)
    {
        return MinimumPoints.ContainsKey(category)
               && Markings.TryGetValue(category, out var worn)
               && worn.Exists(marking => !marking.Forced);
    }
}
