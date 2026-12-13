using Content.Shared._WG.MeleeCombat;
using Content.Shared.StatusIcon.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._WG.MeleeCombat;

/// <summary>
/// Shows a fighter's melee openings over its head: exposed after a parry or a broken guard, vulnerable after falling
/// for a feint, and riposte ready.
/// </summary>
public sealed partial class WGMeleeStatusIconSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;

    private static readonly ProtoId<WGMeleeIconPrototype> Exposed = "WGMeleeIconExposed";
    private static readonly ProtoId<WGMeleeIconPrototype> Vulnerable = "WGMeleeIconVulnerable";
    private static readonly ProtoId<WGMeleeIconPrototype> Riposte = "WGMeleeIconRiposte";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGMeleeStatusComponent, GetStatusIconsEvent>(OnStatusIcons);
        SubscribeLocalEvent<WGMeleeCombatantComponent, GetStatusIconsEvent>(OnCombatantIcons);
    }

    private void OnStatusIcons(Entity<WGMeleeStatusComponent> ent, ref GetStatusIconsEvent args)
    {
        if (Opening(ent.Comp) is { } icon)
            args.StatusIcons.Add(_prototypes.Index(icon));
    }

    private void OnCombatantIcons(Entity<WGMeleeCombatantComponent> ent, ref GetStatusIconsEvent args)
    {
        if (_timing.CurTime >= ent.Comp.RiposteUntil)
            return;

        args.StatusIcons.Add(_prototypes.Index(Riposte));
    }

    private ProtoId<WGMeleeIconPrototype>? Opening(WGMeleeStatusComponent status)
    {
        var now = _timing.CurTime;
        if (now < status.ExposedUntil)
            return Exposed;

        if (now < status.VulnerableUntil)
            return Vulnerable;

        return null;
    }
}
