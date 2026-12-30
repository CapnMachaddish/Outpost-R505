using Content.Shared._NF.Cloning;
using Content.Shared.Stacks;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceVox.OwedToken;

/// <summary>Scratches what it owes into a scrap of metal, and settles it by biting the token in half.</summary>
[RegisterComponent, Access(typeof(WGOwedTokenSystem))]
public sealed partial class WGTokenMakerComponent : Component, ITransferredByCloning
{
    [DataField]
    public EntProtoId Action = "WGActionScratchToken";

    [ViewVariables]
    public EntityUid? ActionEntity;

    [DataField]
    public EntProtoId Token = "WGOwedToken";

    /// <summary>The metal one token takes a sheet of.</summary>
    [DataField]
    public ProtoId<StackPrototype> Metal = "Steel";

    [DataField]
    public TimeSpan ScratchTime = TimeSpan.FromSeconds(5);

    /// <summary>The most characters a favour has.</summary>
    [DataField]
    public int MaxLength = 60;

    /// <summary>The most unpaid tokens one character gives in a round. Lost and stored ones still count.</summary>
    [DataField]
    public int MaxUnpaid = 3;

    /// <summary>The database's number for this body's character, which every round knows it by.</summary>
    [DataField]
    public int? Profile;

    /// <summary>What it is scratching right now.</summary>
    [ViewVariables]
    public string? Favour;
}
