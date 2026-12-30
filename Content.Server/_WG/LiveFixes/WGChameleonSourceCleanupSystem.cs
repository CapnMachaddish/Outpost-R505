using Content.Shared.Polymorph.Components;
using Content.Shared.Polymorph.Systems;

namespace Content.Server._WG.LiveFixes;

/// <summary>
/// Makes a chameleon disguise forget the object it copied as that object is deleted. The disguise kept pointing at it,
/// so every state sent for the disguise afterwards failed to resolve it.
/// </summary>
public sealed partial class WGChameleonSourceCleanupSystem : EntitySystem
{
    [Dependency] private SharedChameleonProjectorSystem _chameleon = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<EntityTerminatingEvent>(OnTerminating);
    }

    private void OnTerminating(ref EntityTerminatingEvent args)
    {
        var disguises = EntityQueryEnumerator<ChameleonDisguiseComponent>();
        while (disguises.MoveNext(out var uid, out var disguise))
        {
            if (disguise.SourceEntity == args.Entity.Owner)
                _chameleon.WGForgetSource((uid, disguise));
        }
    }
}
