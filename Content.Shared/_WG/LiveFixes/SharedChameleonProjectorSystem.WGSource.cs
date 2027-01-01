using Content.Shared.Polymorph.Components;

namespace Content.Shared.Polymorph.Systems;

public abstract partial class SharedChameleonProjectorSystem
{
    /// <summary>
    /// Stops a disguise pointing at a source object that is going; the source's prototype stays as the fallback.
    /// </summary>
    /// <remarks>
    /// Not dirtied: a client that already drew the disguise keeps its copy, and one sent the state later draws the
    /// prototype.
    /// </remarks>
    public void WGForgetSource(Entity<ChameleonDisguiseComponent> ent)
    {
        ent.Comp.SourceEntity = EntityUid.Invalid;
    }
}
