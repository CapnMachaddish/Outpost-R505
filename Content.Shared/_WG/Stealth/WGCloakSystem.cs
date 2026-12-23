using Content.Shared._WG.Modsuits.Modules;
using Content.Shared._WG.RMCClothing.Ghillie;
using Content.Shared._WG.RMCCore.Stealth;
using Content.Shared._WG.RMCCore.Vents;
using Content.Shared._WG.Xenonids.Burrow;
using Content.Shared._WG.Xenonids.Invisibility;
using Content.Shared.Polymorph.Components;
using Content.Shared.Stealth.Components;

namespace Content.Shared._WG.Stealth;

/// <summary>
/// One answer to whether a body is hidden right now, for anything that finds people. A new way to hide belongs here.
/// Ghosts and observers aren't cloaked: they are off the normal visibility layer.
/// </summary>
public sealed partial class WGCloakSystem : EntitySystem
{
    /// <summary>
    /// Whether a cloak of any kind is on, however well it hides at the moment: stealth (suits, camouflage, abilities),
    /// a modsuit's cloak, a ghillie suit, the RMC and xeno invisibilities, a burrow, a vent or a projected disguise.
    /// </summary>
    public bool IsCloaked(EntityUid uid)
    {
        return TryComp<StealthComponent>(uid, out var stealth) && stealth.Enabled
               || HasComp<ModCloakedComponent>(uid)
               || HasComp<WGGhillieHiddenComponent>(uid)
               || HasComp<EntityActiveInvisibleComponent>(uid)
               || TryComp<EntityTurnInvisibleComponent>(uid, out var turned) && turned.Enabled
               || HasComp<XenoActiveInvisibleComponent>(uid)
               || TryComp<XenoBurrowComponent>(uid, out var burrow) && (burrow.Active || burrow.Tunneling)
               || HasComp<VentCrawlingComponent>(uid)
               || HasComp<ChameleonDisguisedComponent>(uid);
    }
}
