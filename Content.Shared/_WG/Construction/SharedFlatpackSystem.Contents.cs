using Content.Shared.Construction.Components;
using Content.Shared.Examine;
using Robust.Shared.Utility;

namespace Content.Shared.Construction;

public abstract partial class SharedFlatpackSystem
{
    /// <summary>Adds the name and description of what a flatpack builds to its examine text (#350).</summary>
    private void ExamineContents(Entity<FlatpackComponent> ent, ExaminedEvent args)
    {
        if (ent.Comp.Entity is not { } built
            || !PrototypeManager.TryIndex(built, out var proto)
            || string.IsNullOrWhiteSpace(proto.Description))
            return;

        args.PushMarkup(Loc.GetString("wg-flatpack-examine-contents",
            ("name", FormattedMessage.EscapeText(proto.Name)),
            ("description", FormattedMessage.EscapeText(proto.Description))));
    }
}
