using Content.Shared.Actions;
using Content.Shared.DoAfter;
using Robust.Shared.Serialization;
using Content.Shared.Damage.Components;
using Robust.Shared.GameStates;

namespace Content.Shared._WG.Liquids;

/// <summary>Marks the underwater map, including the shallows at the foot of an island.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WGSwimBelowComponent : Component;

/// <summary>Swim between open water and the bed using the character's action bar.</summary>
public sealed partial class WGSwimActionEvent : InstantActionEvent;

/// <summary>Stamina reserved just below combat paralysis so a tired swimmer can still reach shore.</summary>
public static class WGSwimming
{
    public const float MinimumDepth = 1f;
    public const float EffortPerSecond = 100f / 60f;

    /// <summary>Waders stand on the bottom. Swimmers float lower as they tire.</summary>
    public static float Waterline(float depth, float height, float reserve, bool submerged = false)
    {
        if (submerged)
            return height * 1.04f;
        if (depth < MinimumDepth)
            return Math.Clamp(depth * 0.56f, 0f, height * 0.54f);

        if (reserve <= 0f)
            return height * 1.04f;

        var fatigue = 1f - Math.Clamp(reserve, 0f, 1f);
        return height * (0.54f + 0.18f * fatigue * fatigue);
    }

    /// <summary>Remaining stamina available for keeping the swimmer's face above water.</summary>
    public static float Reserve(StaminaComponent stamina) =>
        stamina.Critical ? 0f : Math.Max(0f, stamina.CritThreshold - 0.1f - stamina.StaminaDamage);
}

/// <summary>Natural swimming modifiers applied before equipment.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WGSwimAffinityComponent : Component
{
    /// <summary>Multiplier for swimming speed and dive strokes.</summary>
    [DataField] public float Speed = 1f;

    /// <summary>Multiplier for swimming stamina costs.</summary>
    [DataField] public float Effort = 1f;
}

/// <summary>Equipment effects apply only in the appropriate worn slots.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WGSwimGearComponent : Component
{
    [DataField] public bool Flotation;
    [DataField] public float Speed = 1f;
    [DataField] public float Effort = 1f;
}

/// <summary>One end of a tow: a swimmer with someone in tow is slower and tires sooner, and the one in tow is held up.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGSwimTowComponent : Component
{
    /// <summary>Multiplier for swimming speed and dive strokes.</summary>
    [DataField, AutoNetworkedField] public float Speed = 1f;

    /// <summary>Multiplier for swimming stamina costs.</summary>
    [DataField, AutoNetworkedField] public float Effort = 1f;

    /// <summary>Keeps the head above the surface without any effort. It gives no air underwater.</summary>
    [DataField, AutoNetworkedField] public bool HeldUp;
}

/// <summary>Finish an ascent or descent after a swim stroke.</summary>
[Serializable, NetSerializable]
public sealed partial class WGSwimStrokeEvent : SimpleDoAfterEvent
{
    public bool Ascending;
    public NetEntity From;
}
