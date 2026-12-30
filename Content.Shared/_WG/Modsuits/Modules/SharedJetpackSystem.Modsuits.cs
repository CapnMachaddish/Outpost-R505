using Content.Shared._WG.Modsuits.Modules;
using Content.Shared.Movement.Components;

namespace Content.Shared.Movement.Systems;

public abstract partial class SharedJetpackSystem
{
    /// <summary>Whether a pack is a modsuit's jetpack module, which only the suit it is in switches on and powers.</summary>
    private bool WgIsSuitModule(EntityUid uid)
    {
        return HasComp<ModJetpackModuleComponent>(uid);
    }

    /// <summary>Whether a lit pack's wearer is in a planet's atmosphere, which a hull can carry them into unnoticed.</summary>
    public bool WgFlyingInAtmosphere(Entity<JetpackComponent> pack)
    {
        return pack.Comp.JetpackUser is { } wearer && WgInAtmosphere(wearer, pack);
    }
}
