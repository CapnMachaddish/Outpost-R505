using Content.Shared._NF.Cloning;
using Content.Shared._WG.MeleeCombat;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.RaceOni.OpenHands;

/// <summary>
/// The schools of fighting a pair of empty hands was taught. Each is an attack mode, and the attack mode key goes round
/// them. Players pick theirs as traits.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class WGHandSchoolsComponent : Component, ITransferredByCloning
{
    /// <summary>What everyone's hands can do, and the first in the round.</summary>
    [DataField]
    public ProtoId<WGMeleeModePrototype> Plain = "WGMeleeModePlainHands";

    /// <summary>Those someone who picked none knows.</summary>
    [DataField]
    public List<ProtoId<WGMeleeModePrototype>> Usual = new() { "WGMeleeModeMountain", "WGMeleeModeRiver" };

    /// <summary>How many one body can know.</summary>
    [DataField]
    public int Max = 2;

    /// <summary>Those picked at creation.</summary>
    [DataField]
    public List<ProtoId<WGMeleeModePrototype>> Picked = new();

    /// <summary>The one that comes to someone who is really drunk, on top of the others.</summary>
    [DataField]
    public ProtoId<WGMeleeModePrototype> Hidden = "WGMeleeModeDrunk";

    [ViewVariables]
    public bool Drunk;

    /// <summary>The round as it stands.</summary>
    [ViewVariables, AutoNetworkedField]
    public List<ProtoId<WGMeleeModePrototype>> Modes = new();

    /// <summary>How long a change of stance takes.</summary>
    [DataField]
    public TimeSpan ChangeTime = TimeSpan.FromSeconds(1);

    /// <summary>When the new stance is settled.</summary>
    [ViewVariables, AutoNetworkedField, AutoPausedField]
    public TimeSpan ReadyAt;
}
