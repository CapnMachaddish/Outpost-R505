using Content.Shared.Item;
using Content.Shared.Whitelist;
using Robust.Shared.Audio;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceRodentia.Nest;

/// <summary>A nest that comforts whoever lies in it, and hides a few small things of its owner's.</summary>
[RegisterComponent, Access(typeof(WGNestSystem))]
public sealed partial class WGRodentiaNestComponent : Component
{
    public const string ContainerId = "wg_rodentia_nest";

    /// <summary>How many things fit between the layers.</summary>
    [DataField]
    public int Capacity = 6;

    [DataField]
    public ProtoId<ItemSizePrototype> MaxItemSize = "Small";

    /// <summary>What can't be hidden here.</summary>
    [DataField]
    public EntityWhitelist Blacklist = new();

    /// <summary>How long it takes to search the nest, or to pull it apart.</summary>
    [DataField]
    public TimeSpan SearchDelay = TimeSpan.FromSeconds(5);

    [DataField]
    public SoundSpecifier RustleSound = new SoundCollectionSpecifier("storageRustle");

    /// <summary>The player it belongs to. A nest that comes with a saved ship belongs to nobody.</summary>
    [ViewVariables]
    public NetUserId? Player;

    /// <summary>The body that built it, which owns it if no player was in there.</summary>
    [ViewVariables]
    public EntityUid? Builder;

    /// <summary>When whoever lies in it gets comfort next.</summary>
    [ViewVariables]
    public TimeSpan NextComfort;
}
