using Content.Shared.FixedPoint;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceDiona;

/// <summary>What a Diona gives those around it in spring and in autumn.</summary>
[RegisterComponent, Access(typeof(WGSeasonGiftSystem))]
public sealed partial class WGSeasonGiftComponent : Component
{
    /// <summary>What a tap costs in sap, and what it gives. No tap leaves less than this share of their sap.</summary>
    [DataField]
    public FixedPoint2 TapCost = 20;

    [DataField]
    public float TapFloor = 0.5f;

    [DataField]
    public TimeSpan TapTime = TimeSpan.FromSeconds(5);

    [DataField]
    public TimeSpan AskTime = TimeSpan.FromSeconds(20);

    [DataField]
    public EntProtoId Sap = "WGPressedSap";

    /// <summary>The leaves that fall in autumn, and how often. None fall where a heap still lies.</summary>
    [DataField]
    public EntProtoId Leaves = "WGLeafHeap";

    [DataField]
    public TimeSpan LeafTime = TimeSpan.FromMinutes(5);

    /// <summary>How far round it crops grow faster, and by what share.</summary>
    [DataField]
    public float CropRange = 3f;

    [DataField]
    public float CropSpeed = 0.25f;

    [ViewVariables]
    public TimeSpan NextLeaves;

    [ViewVariables]
    public TimeSpan NextCrops;
}

/// <summary>Someone who has asked a Diona for its sap.</summary>
[RegisterComponent, Access(typeof(WGSeasonGiftSystem))]
public sealed partial class WGSapAskerComponent : Component
{
    [ViewVariables]
    public EntityUid Diona;
}

/// <summary>Sap that stops one bleeding wound it is pressed on.</summary>
[RegisterComponent, Access(typeof(WGSeasonGiftSystem))]
public sealed partial class WGPressedSapComponent : Component
{
    [DataField]
    public TimeSpan PressTime = TimeSpan.FromSeconds(3);

    [DataField]
    public SoundSpecifier Sound = new SoundPathSpecifier("/Audio/Items/Medical/ointment_end.ogg");
}

/// <summary>A heap of fallen leaves, so a Diona knows where one lies already.</summary>
[RegisterComponent]
public sealed partial class WGLeafHeapComponent : Component;
