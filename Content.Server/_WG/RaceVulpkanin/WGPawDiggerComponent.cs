using System.Numerics;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceVulpkanin;

/// <summary>Paws that dig soft planet ground, and the two actions that go with them.</summary>
[RegisterComponent, Access(typeof(WGGroundNoseSystem), typeof(WGBuriedCacheSystem))]
public sealed partial class WGPawDiggerComponent : Component
{
    [DataField]
    public EntProtoId DigAction = "WGActionPawDig";

    [ViewVariables]
    public EntityUid? DigActionEntity;

    [DataField]
    public EntProtoId SniffAction = "WGActionSniffGround";

    [ViewVariables]
    public EntityUid? SniffActionEntity;

    [DataField]
    public TimeSpan SniffDelay = TimeSpan.FromSeconds(1.5);

    /// <summary>How long a hole for a cache takes, and digging a buried one up again.</summary>
    [DataField]
    public TimeSpan CacheDigDelay = TimeSpan.FromSeconds(12);

    [DataField]
    public TimeSpan CacheCoverDelay = TimeSpan.FromSeconds(6);

    [DataField]
    public SoundSpecifier DigSound = new SoundPathSpecifier("/Audio/Items/shovel_dig.ogg", AudioParams.Default.WithVolume(-6f));

    /// <summary>The one hole or buried cache of a digger nobody is playing. A player's is kept by player instead.</summary>
    [ViewVariables]
    public EntityUid? Cache;

    [ViewVariables]
    public Vector2 LastPosition;

    [ViewVariables]
    public TimeSpan StillSince;

    [ViewVariables]
    public TimeSpan NextCue;
}

/// <summary>Raised on a digger that uses its Dig action, until one system has something to do with the ground there.</summary>
[ByRefEvent]
public record struct WGPawDigEvent(bool Handled = false);

/// <summary>Raised on a digger that has stood still on open ground for a moment, with its nose working.</summary>
[ByRefEvent]
public readonly record struct WGNoseSettledEvent;

/// <summary>Raised on a digger that has finished sniffing the ground, for each system to show what is there.</summary>
[ByRefEvent]
public record struct WGGroundSniffedEvent(bool Found = false);
