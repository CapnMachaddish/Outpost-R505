using Content.Shared._Shitmed.Targeting;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.LimbTargeting;

/// <summary>The limbs a custom body was made with, attached or not, so that each keeps its number when another is lost.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGLimbPlacesComponent : Component
{
    /// <summary>In the order they are numbered in.</summary>
    [ViewVariables, AutoNetworkedField]
    public List<WGLimbPlace> Places = new();

    /// <summary>Whether none of them holds anything, so that having no hands is no loss.</summary>
    [ViewVariables, AutoNetworkedField]
    public bool Handless;

    /// <summary>Whether its head isn't drawn: it is in the torso, and what is aimed at either can hit it.</summary>
    [ViewVariables, AutoNetworkedField]
    public bool HidesHead;
}

/// <summary>One limb of a custom body: its <see cref="WGLimbComponent.Order"/>, and that of what it hangs from.</summary>
/// <param name="Zone">Its own zone.</param>
/// <param name="Zones">The zones it is hit in: that, and those of limbs the body lacks and it does the work of.</param>
[Serializable, NetSerializable]
public readonly record struct WGLimbPlace(int Order, int On, string Name, TargetBodyPart Zone, TargetBodyPart Zones);
