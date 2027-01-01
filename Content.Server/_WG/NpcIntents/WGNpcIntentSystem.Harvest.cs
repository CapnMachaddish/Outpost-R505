using System.Diagnostics.CodeAnalysis;
using Content.Server._WG.Numob;
using Content.Server._WG.Wolfmed.Gore;
using Content.Server._WG.Wolfmed.Wounds;
using Content.Shared._WG.NpcIntents;
using Content.Shared.CombatMode;
using Content.Shared.FixedPoint;
using Content.Shared.IdentityManagement;
using Content.Shared.Popups;
using Content.Shared.Stunnable;
using Robust.Server.Audio;
using Robust.Shared.Audio;
using Robust.Shared.Map;
using Robust.Shared.Player;

namespace Content.Server._WG.NpcIntents;

// The harvest of a set with a wind-up: the NPC pins its victim, cuts for a while, and can be broken off it.
public sealed partial class WGNpcIntentSystem
{
    private static readonly SoundSpecifier CutSound = new SoundPathSpecifier("/Audio/Weapons/bladeslice.ogg");
    private static readonly SoundSpecifier HarvestSound = new SoundPathSpecifier("/Audio/Effects/gib2.ogg");

    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private WolfmedDismembermentSystem _dismemberment = default!;
    [Dependency] private WolfmedGoreSystem _gore = default!;
    [Dependency] private WolfmedWoundSfxSystem _woundSfx = default!;

    /// <summary>Whether the NPC's endpoint is a harvest its set gives a wind-up.</summary>
    private bool WindsUp(WGNpcIntentComponent comp, [NotNullWhen(true)] out WGNpcIntentSetPrototype? set)
    {
        set = null;
        if (comp.Active != WGNpcIntentKind.Harvest)
            return false;

        set = _proto.Index(comp.Set);
        return set.HarvestWindup > 0f;
    }

    /// <summary>Whether the NPC is in the middle of a wind-up, or waiting to try again after a broken one.</summary>
    private bool Harvesting(EntityUid npc)
    {
        return TryComp(npc, out WGNpcIntentComponent? comp) && (comp.WindupEnd != null || comp.NextTry != null);
    }

    private bool Floored(EntityUid npc) => HasComp<StunnedComponent>(npc) || HasComp<KnockedDownComponent>(npc);

    private void TickHarvest(Entity<WGNpcIntentComponent> ent, EntityUid victim, WGNpcIntentSetPrototype set, float near, TimeSpan now)
    {
        var comp = ent.Comp;
        if (!IsDowned(victim))
        {
            FightOn(ent, victim);
            return;
        }

        if (comp.WindupEnd is { } end)
        {
            if (near > comp.TakeRange || Floored(ent))
                BreakWindup(ent, victim, set);
            else if (now >= end)
                Take(ent, victim);
            else if (near > 0.1f)
                _rotate.TryFaceCoordinates(ent, _transform.GetMapCoordinates(victim).Position);

            return;
        }

        if (comp.NextTry is { } next)
        {
            if (now < next)
                return;

            comp.NextTry = null;
            comp.PhaseEnd = now + TimeSpan.FromSeconds(comp.TakeSeconds);
            Walk(ent, new EntityCoordinates(victim, default), comp.TakeSeconds);
        }

        // A brain with the intent tree starts the wind-up as its Taking step.
        if (near <= comp.TakeRange && !Floored(ent) && !TreeRuns(ent))
            StartWindup(ent, victim, set);
        else if (now >= comp.PhaseEnd)
            SpendTry(ent, set);
    }

    /// <summary>Pins the victim and starts cutting, in view of everyone.</summary>
    private void StartWindup(Entity<WGNpcIntentComponent> ent, EntityUid victim, WGNpcIntentSetPrototype set)
    {
        ent.Comp.WindupEnd = _timing.CurTime + TimeSpan.FromSeconds(set.HarvestWindup);
        Stay(ent, set.HarvestWindup);

        var npc = Identity.Entity(ent, EntityManager);
        _popup.PopupEntity(Loc.GetString("wg-npc-intent-harvest-windup-victim", ("npc", npc)), victim, victim, PopupType.LargeCaution);
        _popup.PopupEntity(Loc.GetString("wg-npc-intent-harvest-windup-others", ("npc", npc), ("victim", Identity.Entity(victim, EntityManager))),
            victim, Filter.PvsExcept(victim, entityManager: EntityManager), true, PopupType.MediumCaution);
        _audio.PlayPvs(CutSound, victim);
    }

    /// <summary>A shove breaks the wind-up, whatever else it does to the NPC.</summary>
    private void OnShoved(Entity<WGNpcIntentComponent> ent, ref DisarmedEvent args)
    {
        if (ent.Comp.WindupEnd != null && ent.Comp.Target is { } victim && WindsUp(ent.Comp, out var set))
            BreakWindup(ent, victim, set);
    }

    private void BreakWindup(Entity<WGNpcIntentComponent> ent, EntityUid victim, WGNpcIntentSetPrototype set)
    {
        ent.Comp.WindupEnd = null;
        _popup.PopupEntity(Loc.GetString("wg-npc-intent-harvest-broken"), victim, victim, PopupType.Medium);
        SpendTry(ent, set);
    }

    /// <summary>Counts a failed try: it stands a moment and goes again, or gives up after its last.</summary>
    private void SpendTry(Entity<WGNpcIntentComponent> ent, WGNpcIntentSetPrototype set)
    {
        if (++ent.Comp.Tries >= set.HarvestTries)
        {
            Say(ent, set.HarvestLostLines);
            Leave(ent);
            return;
        }

        ent.Comp.NextTry = _timing.CurTime + TimeSpan.FromSeconds(set.HarvestRetryDelay);
        Stay(ent, set.HarvestRetryDelay);
    }

    /// <summary>Keeps a brain without the intent tree from walking off; the tree stands still by itself.</summary>
    private void Stay(Entity<WGNpcIntentComponent> ent, float seconds)
    {
        if (ent.Comp.Holds)
            return;

        // Not a stand down: a crewman stood down goes back to work. A tick over, so it doesn't run out early.
        _commands.Command(ent, MobCommand.Hold(Transform(ent).Coordinates, 1f,
            TimeSpan.FromSeconds(seconds) + Interval, CommandIssuer) with { Fight = false });
    }

    /// <summary>The victim is back on their feet, so the NPC fights them again.</summary>
    private void FightOn(Entity<WGNpcIntentComponent> ent, EntityUid victim)
    {
        var comp = ent.Comp;
        comp.WindupEnd = null;
        comp.NextTry = null;
        comp.Phase = WGNpcIntentPhase.Fighting;
        comp.LastSeen = _timing.CurTime;
        comp.Cooldowns.Remove(victim);
        _factions.UnignoreEntity(ent.Owner, victim);
        _commands.Clear(ent, CommandIssuer);
        _aggro.Claim(ent.Owner, victim, AggroOwner);
        _jobs.Invalidate(ent);
        Rethink(ent);
    }

    /// <summary>The blood, the sound and the word to the victim when a harvest lands.</summary>
    private void Splatter(Entity<WGNpcIntentComponent> ent, EntityUid victim, WGNpcIntentSetPrototype set)
    {
        // Neither does anything to a body with no blood.
        if (set.HarvestSplatter > 0f && _woundSfx.Profile is { } profile)
        {
            _gore.TrySpawnSplatter(victim, profile.HitSplatter, _gore.GetHitDirection(victim, ent, null),
                FixedPoint2.New(set.HarvestSplatter));
        }

        _dismemberment.TrySpill(victim, FixedPoint2.New(set.HarvestPuddle));
        _audio.PlayPvs(HarvestSound, victim);
        _popup.PopupEntity(Loc.GetString("wg-npc-intent-harvest-landed"), victim, victim, PopupType.LargeCaution);
    }
}