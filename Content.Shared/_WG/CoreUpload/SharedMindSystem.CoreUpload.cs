using Content.Shared.Mind.Components;

namespace Content.Shared.Mind;

public abstract partial class SharedMindSystem
{
    /// <summary>Sets whether examining an entity tells about its mind. Returns what it was.</summary>
    public bool WgShowExamineInfo(Entity<MindContainerComponent?> ent, bool show)
    {
        if (!Resolve(ent, ref ent.Comp, false))
            return false;

        var before = ent.Comp.ShowExamineInfo;
        ent.Comp.ShowExamineInfo = show;
        Dirty(ent);
        return before;
    }
}
