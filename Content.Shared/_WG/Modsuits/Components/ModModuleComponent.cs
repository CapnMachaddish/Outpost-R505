using Content.Shared._WG.Modsuits.Systems;
using Content.Shared.Whitelist;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._WG.Modsuits.Components;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true), AutoGenerateComponentPause]
[Access(typeof(ModSuitSystem))]
public sealed partial class ModModuleComponent : Component
{
    [DataField("moduleType")]
    public ModModuleType Type = ModModuleType.Passive;

    [DataField]
    public int Complexity;

    [DataField, AutoNetworkedField]
    public float IdlePower;

    [DataField, AutoNetworkedField]
    public float ActivePower;

    [DataField, AutoNetworkedField]
    public float UsePower;

    [DataField]
    public TimeSpan Cooldown;

    /// <summary>When the module can be used again, saved relative to the clock so a stored module comes out ready.</summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan NextUse;

    [DataField, AutoNetworkedField]
    public bool Removable = true;

    /// <summary>Whether the suit may hold several copies of this module.</summary>
    [DataField]
    public bool AllowDuplicates;

    [DataField]
    public EntityWhitelist? Incompatible;

    [DataField]
    public List<string> RequiredParts = new();

    [DataField]
    public ModModuleAllowFlags AllowFlags = ModModuleAllowFlags.None;

    [DataField]
    public EntProtoId? Action = "ActionModModule";

    [DataField, AutoNetworkedField]
    public EntityUid? ActionEntity;

    [DataField, AutoNetworkedField]
    public bool Pinned = true;

    [DataField, AutoNetworkedField]
    public bool Active;

    [DataField, AutoNetworkedField]
    public EntityUid? Suit;
}

[Serializable, NetSerializable]
public enum ModModuleType : byte
{
    Passive,
    Usable,
    Toggle,
    Active,
}

[Flags]
[Serializable, NetSerializable]
public enum ModModuleAllowFlags : byte
{
    None = 0,
    Inactive = 1 << 0,
    Unworn = 1 << 1,
    Incapacitated = 1 << 2,
}
