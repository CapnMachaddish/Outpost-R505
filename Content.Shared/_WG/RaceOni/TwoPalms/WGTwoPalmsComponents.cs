using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.RaceOni.TwoPalms;

/// <summary>Someone who can catch a blade between two empty palms.</summary>
[RegisterComponent]
public sealed partial class WGTwoPalmsComponent : Component
{
    /// <summary>How far through its windup a heavy blow has to be, from 0 to 1.</summary>
    [DataField]
    public float From = 0.8f;

    [DataField]
    public float Stamina = 15f;

    [DataField]
    public TimeSpan Cooldown = TimeSpan.FromSeconds(10);

    /// <summary>How long the two pull at most.</summary>
    [DataField]
    public TimeSpan PullTime = TimeSpan.FromSeconds(3);

    /// <summary>The lead in pulls that settles it early.</summary>
    [DataField]
    public float Lead = 8f;

    /// <summary>Heat damage an energy blade does to each palm.</summary>
    [DataField]
    public float Burn = 5f;

    /// <summary>How long after winning a second tap tosses the weapon, and how far behind them, in tiles.</summary>
    [DataField]
    public TimeSpan TossTime = TimeSpan.FromSeconds(2);

    [DataField]
    public float TossDistance = 2f;

    [DataField]
    public SoundSpecifier Clap = new SoundCollectionSpecifier("ClapSingle", AudioParams.Default.WithVolume(5f));

    [ViewVariables]
    public TimeSpan Ready;

    /// <summary>The weapon they won last, and until when a tap tosses it.</summary>
    [ViewVariables]
    public EntityUid? Won;

    [ViewVariables]
    public TimeSpan TossUntil;
}

/// <summary>One of two people with a blade between them. Neither can do anything but pull.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class WGPalmLockComponent : Component
{
    /// <summary>How far ahead the one whose palms they are is, from -1 to 1. Shown over their head.</summary>
    [ViewVariables, AutoNetworkedField]
    public float Lead;

    /// <summary>Whether these are the palms, not the blade.</summary>
    [ViewVariables, AutoNetworkedField]
    public bool Palms;

    [ViewVariables]
    public EntityUid Other;

    [ViewVariables]
    public EntityUid Weapon;

    [ViewVariables]
    public float Pulls;

    [ViewVariables, AutoPausedField]
    public TimeSpan NextPull;

    [ViewVariables, AutoPausedField]
    public TimeSpan Until;
}

/// <summary>Sent by a client each time its player clicks while a click means something else: a pull, or a trip from the floor.</summary>
[Serializable, NetSerializable]
public sealed class WGOniClickEvent : EntityEventArgs;

/// <summary>Raised on a body as its guard key goes down, before it raises guard. Set <see cref="Handled"/> to take the key.</summary>
[ByRefEvent]
public record struct WGGuardTapEvent(bool Handled = false);
