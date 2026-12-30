using System.Numerics;
using Content.Shared.Alert;
using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.RaceVulpkanin;

/// <summary>Raised on a tracker when it has smelled something for long enough to pick its scent up.</summary>
[Serializable, NetSerializable]
public sealed partial class WGTakeScentDoAfterEvent : SimpleDoAfterEvent;

/// <summary>Raised on a tracker that clicks its alert to let the scent go.</summary>
public sealed partial class WGDropScentAlertEvent : BaseAlertEvent;

/// <summary>What a wisp stands for, which sets its color.</summary>
[Serializable, NetSerializable]
public enum WGWispKind : byte
{
    Trail,
    Cache,
    Truffle,
}

/// <summary>One wisp of smell on the ground: where on its grid, and how strong from 0 to 1.</summary>
[Serializable, NetSerializable]
public readonly record struct WGWisp(Vector2 Position, float Strength);

/// <summary>Sent to one player: every wisp of a kind their nose finds now, in place of the last ones.</summary>
[Serializable, NetSerializable]
public sealed class WGNoseWispsEvent : EntityEventArgs
{
    public WGWispKind Kind;

    /// <summary>The grid the wisps lie on.</summary>
    public NetEntity Grid;

    public List<WGWisp> Wisps = new();

    /// <summary>Seconds until they fade unless sent again.</summary>
    public float Seconds;
}
