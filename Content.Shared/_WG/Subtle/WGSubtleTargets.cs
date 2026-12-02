namespace Content.Shared._WG.Subtle;

/// <summary>Naming and command words for Subtler targets, shared so the client's list and the server agree.</summary>
public static class WGSubtleTargets
{
    /// <summary>The <c>subtler</c> command's word for <see cref="WGSubtlerReach.Near"/>.</summary>
    public const string NearWord = "near";

    /// <summary>The <c>subtler</c> command's word for <see cref="WGSubtlerReach.SameTile"/>.</summary>
    public const string SameTileWord = "tile";

    /// <summary>
    /// <paramref name="name"/>, or with the first of (2), (3), ... that makes it differ from every name in
    /// <paramref name="taken"/>, so two people of the same name can be told apart in a list.
    /// </summary>
    public static string UniqueName(string name, ICollection<string> taken)
    {
        var unique = name;
        var suffix = 1;
        while (taken.Contains(unique))
        {
            suffix++;
            unique = $"{name} ({suffix})";
        }

        return unique;
    }
}
