using System.Numerics;
using Content.Shared.Chemistry.Components;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._WG.Liquids;

/// <summary>Visual finish only. Damage and protection remain with the reagent or ability.</summary>
[Serializable, NetSerializable]
public enum WGFinish : byte
{
    Stain,
    Blood,
    Water,
    Acid,
    Oil,
    Alcohol,
    Spatter,
}

/// <summary>Up to three chassis-local impact positions in metres, with visual strength in Z.</summary>
[Serializable, NetSerializable, DataRecord]
public sealed partial record WGSpitPattern(Vector3 A = default, Vector3 B = default, Vector3 C = default);

/// <summary>One bounded, cosmetic stain on the exposed surface. Never a source of reagent.</summary>
[Serializable, NetSerializable, DataRecord]
public readonly partial record struct WGStain(Color Tint, WGFinish Finish, float Coverage, float Seed,
    [property: DataField(customTypeSerializer: typeof(TimeOffsetSerializer))] TimeSpan WetUntil,
    Vector2 Face = default, WGSpitPattern? Impacts = null)
{
    /// <summary>Blood stays fresh for ten seconds and then loses its sheen over the next twenty-five.</summary>
    public float Freshness(TimeSpan now) => Math.Clamp((float) (WetUntil - now).TotalSeconds / 25f, 0f, 1f);

    /// <summary>Examination and dripping use the same threshold and drying clock.</summary>
    public bool Soaked(TimeSpan now) => Coverage >= 0.65f && WetUntil > now;
}

/// <summary>Visible stain on a body, the garment worn over it, or a machine.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class WGCoatingComponent : Component
{
    /// <summary>Server-only stain under anything worn over this entity.</summary>
    [DataField] public WGStain Own;

    /// <summary>Dominant reagent, retained on the server for close examination.</summary>
    [DataField] public string? Reagent;

    /// <summary>Server-only: what else is in <see cref="Own"/> besides blood, for whatever takes only the blood off.</summary>
    [DataField] public WGStain Mixed;

    /// <summary>Dominant reagent of <see cref="Mixed"/>.</summary>
    [DataField] public string? MixedReagent;

    /// <summary>
    /// Server-only: when the last blood to join <see cref="Own"/> dries. Nothing else that wets the stain moves it, so dried
    /// blood stays dried.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer))] public TimeSpan FreshUntil;

    /// <summary>Server-only: how much of the coverage is blood, whatever it is mixed with.</summary>
    [DataField] public float Blood;

    /// <summary>How much of <see cref="Blood"/> had dried when the last new blood fell on it.</summary>
    [DataField] public float DriedBlood;

    /// <summary>Unspent ignition heat from a real dose, independent of blended visual coverage.</summary>
    public float IgnitionHeat;

    /// <summary>What observers see, including a worn outer layer.</summary>
    [AutoNetworkedField] public WGStain Visible;

    /// <summary>Blood on worn footwear, with coverage in alpha. Independent of the torso stain.</summary>
    [AutoNetworkedField] public Color BootBlood;
}

/// <summary>One contact per mixture, independent of how many reagents have touch effects.</summary>
[ByRefEvent]
public readonly record struct WGSurfaceTouchEvent(EntityUid Target, Solution Mixture);

/// <summary>Clipped paths in grid space for a single burst of client-side droplets.</summary>
[Serializable, NetSerializable]
public sealed class WGSplashEvent : EntityEventArgs
{
    public NetEntity Grid;
    public Vector2 Origin;
    public Vector2[] Ends = Array.Empty<Vector2>();
    public Color Tint;
    public bool Mist;
}
/// <summary>One current-driven release, rendered locally without droplet entities.</summary>
[Serializable, NetSerializable]
public sealed class WGPlumeEvent : EntityEventArgs
{
    public NetEntity Grid;
    public Vector2 Origin;
    public Vector2 Flow;
    public Color Tint;
    public float Strength;
}
