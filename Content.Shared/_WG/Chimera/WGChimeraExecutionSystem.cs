using Content.Shared.Tag;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.Chimera;

/// <summary>
/// Refuses a fleshbeast the Execute verb on itself: its death drops the body it was made from with the mind back in it,
/// so ending itself was a free way back.
/// </summary>
public sealed partial class WGChimeraExecutionSystem : EntitySystem
{
    private static readonly ProtoId<TagPrototype> ChimeraTag = "Chimera";

    [Dependency] private TagSystem _tags = default!;

    /// <summary>True when the attacker is a fleshbeast about to execute itself.</summary>
    public bool RefusesSelfExecution(EntityUid victim, EntityUid attacker)
    {
        return victim == attacker && _tags.HasTag(victim, ChimeraTag);
    }
}
