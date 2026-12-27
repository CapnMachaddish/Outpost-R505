using System.Numerics;
using Content.Shared._WG.InnateOrgans;
using Content.Shared.Actions;
using Content.Shared.Damage;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.Server._WG.InnateOrgans;

/// <summary>Glowing skin: a light of the colour that was picked, on the body for as long as the organ works.</summary>
public sealed partial class GlowOrganSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedPointLightSystem _light = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private WingedFlightSystem _suits = default!;

    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(1);

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGGlowOrganComponent, InnateOrganBuiltEvent>(OnBuilt);
        SubscribeLocalEvent<WGGlowOrganComponent, InnateOrganWorkingEvent>(OnWorking);
        SubscribeLocalEvent<WGGlowOrganComponent, WGToggleGlowActionEvent>(OnToggle);
    }

    private void OnBuilt(Entity<WGGlowOrganComponent> ent, ref InnateOrganBuiltEvent args)
    {
        if (args.Pick.Settings.TryGetValue(ent.Comp.Setting, out var name) && ent.Comp.Colours.TryGetValue(name, out var colour))
            ent.Comp.Colour = colour;
    }

    private void OnWorking(Entity<WGGlowOrganComponent> ent, ref InnateOrganWorkingEvent args)
    {
        QueueDel(ent.Comp.LightEntity);
        ent.Comp.LightEntity = null;
        if (!args.Working)
        {
            QueueDel(ent.Comp.ActionEntity);
            ent.Comp.ActionEntity = null;
            return;
        }

        _actions.AddAction(args.Body, ref ent.Comp.ActionEntity, ent.Comp.Action, ent);

        // A light of its own, as some bodies have one for something else.
        var light = SpawnAttachedTo(ent.Comp.Light, new EntityCoordinates(args.Body, Vector2.Zero));
        ent.Comp.LightEntity = light;
        _light.SetColor(light, ent.Comp.Colour);
        Refresh(ent, args.Body);
    }

    private void OnToggle(Entity<WGGlowOrganComponent> ent, ref WGToggleGlowActionEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        ent.Comp.Dimmed = !ent.Comp.Dimmed;
        _popup.PopupEntity(Loc.GetString(!ent.Comp.Dimmed ? "wg-glow-on" : IsHurt(ent, args.Performer) ? "wg-glow-hurt" : "wg-glow-off"),
            args.Performer, args.Performer);
        Refresh(ent, args.Performer);
    }

    private bool IsHurt(Entity<WGGlowOrganComponent> ent, EntityUid body)
    {
        return TryComp<DamageableComponent>(body, out var damage) && damage.TotalDamage >= ent.Comp.Hurt;
    }

    private void Refresh(Entity<WGGlowOrganComponent> ent, EntityUid body)
    {
        if (ent.Comp.LightEntity is not { } light || TerminatingOrDeleted(light))
            return;

        _light.SetEnabled(light, (!ent.Comp.Dimmed || IsHurt(ent, body)) && !_mobs.IsDead(body) && !_suits.InHardsuit(body));
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var query = EntityQueryEnumerator<WGGlowOrganComponent, WGInnateOrganComponent>();
        while (query.MoveNext(out var uid, out var glow, out var organ))
        {
            if (organ.WorksIn is not { } body || _timing.CurTime < glow.NextCheck)
                continue;

            glow.NextCheck = _timing.CurTime + Interval;
            Refresh((uid, glow), body);
        }
    }
}
