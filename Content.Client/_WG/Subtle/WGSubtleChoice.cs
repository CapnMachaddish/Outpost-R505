using Content.Shared._WG.Subtle;

namespace Content.Client._WG.Subtle;

/// <summary>
/// What the composer's target list holds: a Subtle, which ghosts see, or a Subtler with its reach and, for one person,
/// who.
/// </summary>
public readonly record struct WGSubtleChoice(bool Subtler, WGSubtlerReach Reach, NetEntity Target, string? Name)
{
    /// <summary>How many entries the target list starts with that are ranges; the people in view follow them.</summary>
    public const int Ranges = 3;

    /// <summary>The plain Subtle: everyone next to the sender, and ghosts.</summary>
    public static readonly WGSubtleChoice Subtle = new(false, WGSubtlerReach.Near, NetEntity.Invalid, null);

    /// <summary>The first argument of the <c>subtler</c> command for this choice.</summary>
    public string CommandWord => Reach switch
    {
        WGSubtlerReach.SameTile => WGSubtleTargets.SameTileWord,
        WGSubtlerReach.Person => Target.Id.ToString(),
        _ => WGSubtleTargets.NearWord,
    };

    /// <summary>Whether both pick the same reach and person, whatever name the person goes by now.</summary>
    public bool SameAs(WGSubtleChoice other)
    {
        return Subtler == other.Subtler && Reach == other.Reach && Target == other.Target;
    }
}
