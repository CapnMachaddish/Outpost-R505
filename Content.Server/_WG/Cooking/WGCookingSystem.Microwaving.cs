using Content.Shared.Kitchen.Components;
using Content.Shared.Xenoarchaeology.Artifact.Components;
using Robust.Shared.Audio;

namespace Content.Server._WG.Cooking;

public sealed partial class WGCookingSystem
{
    private static readonly SoundSpecifier MicrowaveBeep = new SoundPathSpecifier("/Audio/Machines/microwave_done_beep.ogg");

    /// <summary>Microwaves an artifact used on a microwave, for the artifact trigger that asks for it.</summary>
    private bool TryMicrowaveArtifact(Entity<WGHearthComponent> ent, EntityUid used, EntityUid user)
    {
        if (!ent.Comp.Microwaves || !HasComp<XenoArtifactComponent>(used))
            return false;

        if (!Lit(ent))
        {
            _popup.PopupEntity(Loc.GetString("microwave-component-interact-using-no-power"), ent, user);
            return true;
        }

        RaiseLocalEvent(used, new BeingMicrowavedEvent(ent, user, true, true));
        _audio.PlayPvs(MicrowaveBeep, ent);
        _popup.PopupEntity(Loc.GetString("wg-cook-microwaved", ("item", used)), ent, user);
        return true;
    }
}
