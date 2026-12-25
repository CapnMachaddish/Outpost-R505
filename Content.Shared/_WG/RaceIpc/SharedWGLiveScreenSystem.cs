using Content.Shared._WG.RaceProtogen.Visor;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.RaceIpc;

/// <summary>Which markings are screen faces, and which one a head wears.</summary>
public abstract partial class SharedWGLiveScreenSystem : EntitySystem
{
    [Dependency] protected IPrototypeManager Prototypes = default!;

    /// <summary>Whether a face can be put up from the wheel. The faces of the faults can't.</summary>
    public bool IsPickable(string face)
    {
        foreach (var group in Prototypes.EnumeratePrototypes<WGIpcScreenGroupPrototype>())
        {
            foreach (var screen in group.Screens)
            {
                if (screen.Id == face)
                    return true;
            }
        }

        return false;
    }

    /// <summary>The screen marking on the head, or null for a head without one or a body drawn in its own art.</summary>
    public Marking? FindScreen(Entity<WGLiveScreenComponent> ent)
    {
        if (!TryComp<HumanoidAppearanceComponent>(ent, out var humanoid)
            || humanoid.BodyRig != null
            || !humanoid.MarkingSet.Markings.TryGetValue(MarkingCategories.HeadSide, out var worn))
            return null;

        foreach (var marking in worn)
        {
            if (marking.MarkingId == ent.Comp.LowChargeFace.Id
                || marking.MarkingId == ent.Comp.RebootFace.Id
                || marking.MarkingId == ent.Comp.ShutdownFace.Id
                || IsPickable(marking.MarkingId))
                return marking;
        }

        return null;
    }

    /// <summary>What a screen the player made shows about the chassis, or null for nothing.</summary>
    protected static ProtoId<WGVisorMoodPrototype>? ShownMood(WGLiveScreenComponent comp)
    {
        return comp.Fault switch
        {
            WGScreenFault.LowCharge => comp.LowChargeMood,
            WGScreenFault.Reboot => comp.RebootMood,
            WGScreenFault.Shutdown => comp.ShutdownMood,
            _ => (ProtoId<WGVisorMoodPrototype>?) null,
        };
    }

    /// <summary>What goes over the character's own screen now, or null for nothing.</summary>
    public static ProtoId<MarkingPrototype>? Shown(WGLiveScreenComponent comp)
    {
        return comp.Fault switch
        {
            WGScreenFault.LowCharge => comp.LowChargeFace,
            WGScreenFault.Reboot => comp.RebootFace,
            WGScreenFault.Shutdown => comp.ShutdownFace,
            _ => comp.Face,
        };
    }
}
