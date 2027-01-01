using System.Linq;
using Content.Server.Construction.Components;
using Content.Shared._WG.FloorWeld;
using Content.Shared.Construction.Components;
using Content.Shared.Stacks;
using Content.Shared.Tag;

namespace Content.Server.Construction;

public sealed partial class MachineFrameSystem
{
    /// <summary>Whether a floor weld keeps a frame from taking what someone holds up to it; tells them why.</summary>
    private bool WgFloorWelded(EntityUid uid, MachineFrameComponent frame, EntityUid used, EntityUid user)
    {
        // Anything else still reaches the frame, so it can be repaired while welded.
        if (!HasComp<WGFloorWeldComponent>(uid) || !WgFrameTakes(frame, used))
            return false;

        _popupSystem.PopupEntity(Loc.GetString("wg-floor-weld-stuck"), uid, user);
        return true;
    }

    /// <summary>Whether something is a board or a part the frame would pull in.</summary>
    private bool WgFrameTakes(MachineFrameComponent frame, EntityUid used)
    {
        if (!frame.HasBoard)
            return HasComp<MachineBoardComponent>(used);

        if (HasComp<MachinePartComponent>(used))
            return true;

        if (TryComp<StackComponent>(used, out var stack))
            return frame.MaterialRequirements.ContainsKey(stack.StackTypeId);

        if (frame.ComponentRequirements.Keys.Any(name => HasComp(used, Factory.GetRegistration(name).Type)))
            return true;

        return TryComp<TagComponent>(used, out var tags) && frame.TagRequirements.Keys.Any(tag => _tag.HasTag(tags, tag));
    }
}
