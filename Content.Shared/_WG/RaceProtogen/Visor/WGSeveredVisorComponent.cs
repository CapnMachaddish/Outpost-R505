using Content.Shared.Humanoid.Markings;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.RaceProtogen.Visor;

/// <summary>A head that came off a body whose player made its visor. It shows that, dark, in place of the visor marking.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class WGSeveredVisorComponent : Component
{
    /// <summary>The visor, as <see cref="WGVisorCode"/> writes it.</summary>
    [DataField, AutoNetworkedField]
    public string Visor = string.Empty;

    [DataField, AutoNetworkedField]
    public ProtoId<WGVisorHeadPrototype> Head;

    [DataField, AutoNetworkedField]
    public ProtoId<WGVisorMoodPrototype> Mood;

    /// <summary>The visor markings it takes the place of.</summary>
    [DataField, AutoNetworkedField]
    public List<ProtoId<MarkingPrototype>> Markings = new();
}
