using Content.Shared._WG.RaceGoblin.Kitbash;
using Content.Shared.Item;
using Content.Shared.Tools;
using Content.Shared.Whitelist;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server._WG.RaceGoblin.Kitbash;

/// <summary>Rigs tools out of rubbish, and lashes two tools into one.</summary>
[RegisterComponent]
public sealed partial class WGKitbasherComponent : Component
{
    /// <summary>The tools that can be rigged out of rubbish.</summary>
    [DataField]
    public List<EntProtoId> Rigged = new();

    /// <summary>Pieces of rubbish for each rigged tool.</summary>
    [DataField]
    public int Scraps = 3;

    [DataField]
    public TimeSpan RigTime = TimeSpan.FromSeconds(6);

    [DataField]
    public TimeSpan LashTime = TimeSpan.FromSeconds(6);

    [DataField]
    public EntProtoId Lashed = "WGLashedTool";

    /// <summary>The jobs of the tools that can be lashed. Each tool has to do exactly one of them, and nothing else.</summary>
    [DataField]
    public List<ProtoId<ToolQualityPrototype>> Jobs = new();

    /// <summary>What is never lashed, whatever job it does.</summary>
    [DataField]
    public EntityWhitelist? Blacklist;

    /// <summary>The biggest tool that can be lashed.</summary>
    [DataField]
    public ProtoId<ItemSizePrototype> MaxSize = "Normal";

    [DataField]
    public SoundSpecifier Sound = new SoundCollectionSpecifier("storageRustle");
}

/// <summary>A tool made of rubbish. It holds the pieces it was made of, and falls to bits after a few uses or some minutes.</summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class WGRiggedToolComponent : Component
{
    /// <summary>The container with the rubbish it was made of.</summary>
    public const string Scraps = WGLashedToolComponent.RiggedScraps;

    [DataField]
    public int MaxUses = 5;

    /// <summary>Uses left in it.</summary>
    [DataField]
    public int Uses = 5;

    /// <summary>How long it holds together, whatever it is used for.</summary>
    [DataField]
    public TimeSpan Life = TimeSpan.FromMinutes(10);

    /// <summary>When it falls to bits by itself.</summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan FallsApartAt;

    [DataField]
    public SoundSpecifier BreakSound = new SoundCollectionSpecifier("MetalThud");
}

/// <summary>A tool with a quirk.</summary>
[RegisterComponent]
public sealed partial class WGToolQuirkComponent : Component
{
    [DataField]
    public ProtoId<WGToolQuirkPrototype>? Quirk;
}
