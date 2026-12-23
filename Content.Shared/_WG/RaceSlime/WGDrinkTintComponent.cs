using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._WG.RaceSlime;

/// <summary>
/// A clear body that takes on some of the colour of what it drinks, for a while. Only drawn over the body: the skin
/// colour everything else reads never changes.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true), AutoGenerateComponentPause]
public sealed partial class WGDrinkTintComponent : Component
{
    /// <summary>The colour in the body, or null when it is clear.</summary>
    [DataField, AutoNetworkedField]
    public Color? Tint;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan EndsAt;

    [DataField]
    public TimeSpan Duration = TimeSpan.FromMinutes(10);

    /// <summary>How far the skin moves towards the colour at first, from 0 to 1.</summary>
    [DataField]
    public float MaxShift = 1f / 3f;

    /// <summary>How much of one drink it takes.</summary>
    [DataField]
    public FixedPoint2 Needed = 15;

    /// <summary>How vivid or dark a colour has to be to take, from 0 to 1.</summary>
    [DataField]
    public float MinStrength = 0.4f;

    /// <summary>What never colours a body.</summary>
    [DataField]
    public HashSet<ProtoId<ReagentPrototype>> Clear = new();

    /// <summary>What went down since the last colour took. Server only.</summary>
    [ViewVariables]
    public Dictionary<string, FixedPoint2> Sips = new();

    [ViewVariables]
    public TimeSpan LastSip;

    /// <summary>The drink that gave the colour. Server only.</summary>
    [DataField]
    public ProtoId<ReagentPrototype>? Drink;

    /// <summary>Client only: how strong the tint on the sprite is now.</summary>
    [ViewVariables]
    public float Drawn;

    /// <summary>How far the skin has moved towards the colour by now, in twenty steps down to nothing.</summary>
    public float Shift(TimeSpan now)
    {
        if (Tint == null || now >= EndsAt || Duration <= TimeSpan.Zero)
            return 0f;

        var left = Math.Min(1f, (float) ((EndsAt - now) / Duration));
        return MaxShift * MathF.Ceiling(left * 20f) / 20f;
    }

    /// <summary>How vivid or dark a colour is, from 0 for white or clear to 1.</summary>
    public static float Strength(Color color)
    {
        var top = Math.Max(color.R, Math.Max(color.G, color.B));
        var bottom = Math.Min(color.R, Math.Min(color.G, color.B));
        var vivid = top <= 0f ? 0f : (top - bottom) / top;
        return color.A * Math.Max(vivid, 1f - top);
    }
}
