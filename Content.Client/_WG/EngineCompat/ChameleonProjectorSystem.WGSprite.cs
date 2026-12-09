using Content.Shared.Polymorph.Components;
using Robust.Client.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.Client.Polymorph.Systems;

public sealed partial class ChameleonProjectorSystem
{
    [Dependency] private IPrototypeManager _wgProto = default!;
    [Dependency] private SpriteSystem _wgSprite = default!;

    /// <summary>
    /// Draws the disguise as its source: the entity while the client has it, its prototype once it is gone.
    /// </summary>
    /// <remarks>
    /// Since engine v288 a sprite's layers are built as the component is added, so copying the data fields onto a
    /// sprite that was just added left it with none. space-wizards fixed it the same way (#45689).
    /// </remarks>
    private void WGCopySprite(Entity<ChameleonDisguiseComponent> ent)
    {
        Entity<SpriteComponent?> source;
        if (_spriteQuery.TryComp(ent.Comp.SourceEntity, out var live))
            source = (ent.Comp.SourceEntity, live);
        else if (ent.Comp.SourceProto is { } id
                 && _wgProto.TryIndex<EntityPrototype>(id, out var proto)
                 && proto.TryGetComponent<SpriteComponent>(out var drawn, EntityManager.ComponentFactory))
            source = (EntityUid.Invalid, drawn);
        else
            return;

        _wgSprite.CopySprite(source, (ent.Owner, EnsureComp<SpriteComponent>(ent)));
    }
}
