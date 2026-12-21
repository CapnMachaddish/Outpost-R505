using System.Numerics;
using Content.Server._WG.Remade.Abilities;
using Content.Server._WG.Remade.Conversion;
using Content.Server.Body.Components;
using Content.Server.Body.Systems;
using Content.Server.Chat.Systems;
using Content.Shared._WG.Wolfmed.Compat;
using Content.Shared._WG.Vehicles.Grid.Components;
using Content.Shared.Interaction;
using Content.Shared.Body.Systems;
using Content.Shared.Camera;
using Content.Shared.Damage;
using Content.Shared.Database;
using Content.Shared.FixedPoint;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Content.Shared.Weapons.Melee.Events;
using Robust.Shared.Audio;
using Robust.Shared.Player;
using Robust.Shared.Random;

namespace Content.Server._WG.Remade.Holds;

/// <summary>Feeding: the bites a Remade takes out of whoever it holds, and the swarm tearing limbs off the pinned and the helpless.</summary>
public sealed partial class WGRemadeHoldSystem
{
    [Dependency] private BloodstreamSystem _bloodstream = default!;
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedBodySystem _body = default!;
    [Dependency] private SharedCameraRecoilSystem _recoil = default!;
    [Dependency] private WolfmedBodySystem _wolfmedBody = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;

    /// <summary>How far to look for feeders; each one's own reach is checked after.</summary>
    private const float FeederSearch = 3f;

    private static readonly TimeSpan ScreamGap = TimeSpan.FromSeconds(4);
    private static readonly TimeSpan TearRecheck = TimeSpan.FromSeconds(0.5);

    private readonly HashSet<Entity<WGRemadeFeederComponent>> _feeders = new();

    private void InitializeFeeding()
    {
        SubscribeLocalEvent<WGRemadeFeederComponent, MeleeHitEvent>(OnFeederHit);
    }

    /// <summary>
    /// A Remade that strikes someone who is down marks them: with enough of the swarm round them, they come apart. One
    /// that strikes someone another Remade has hold of hits harder for it.
    /// </summary>
    private void OnFeederHit(Entity<WGRemadeFeederComponent> ent, ref MeleeHitEvent args)
    {
        var now = _timing.CurTime;
        var seized = false;
        foreach (var hit in args.HitEntities)
        {
            if (TryComp<GridVehicleMoverComponent>(hit, out var mover))
            {
                SwarmHull(hit, mover, now);
                continue;
            }

            // Before the blow lands, so a limb it severs is counted and the one past the limit is refused.
            Struck(hit, ent);
            if (!seized && HeldByAnother(hit, ent))
            {
                seized = true;
                args.BonusDamage += ent.Comp.OpportunityDamage;
            }

            if (!_mobState.IsCritical(hit) || HasComp<WGRemadeComponent>(hit) || HasComp<WGRemadeAbilitiesComponent>(hit))
                continue;

            MarkHelpless(hit, ent);
        }
    }

    /// <summary>Two or more attackers in reach drag on the hull until it breaks away.</summary>
    private void SwarmHull(EntityUid hull, GridVehicleMoverComponent mover, TimeSpan now)
    {
        _feeders.Clear();
        _lookup.GetEntitiesInRange(_transform.GetMapCoordinates(hull), 5f, _feeders, LookupFlags.Uncontained);
        var count = 0;
        foreach (var feeder in _feeders)
        {
            if (_mobState.IsAlive(feeder) && _interaction.InRangeUnobstructed(feeder.Owner, hull, 1.5f) && ++count >= 5)
                break;
        }

        if (count < 2)
            return;

        mover.SwarmSpeedMultiplier = 1f - 0.15f * (count - 1);
        mover.SwarmSlowdownUntil = now + TimeSpan.FromSeconds(2);
        Dirty(hull, mover);
    }

    /// <summary>
    /// Marks someone who is down as being fed on by this Remade: with enough of the swarm in reach of them, they come
    /// apart.
    /// </summary>
    public void MarkHelpless(EntityUid victim, EntityUid feeder)
    {
        if (!TryComp<WGRemadeFeederComponent>(feeder, out var comp) || !HasComp<MobStateComponent>(victim))
            return;

        var now = _timing.CurTime;
        var held = EnsureComp<WGRemadeHeldComponent>(victim);
        if (now >= held.HelplessUntil && held.Pin == null)
            held.NextTear = now + TimeSpan.FromSeconds(comp.TearEvery * 0.5f);

        held.HelplessUntil = now + TimeSpan.FromSeconds(comp.HelplessTime);
    }

    /// <summary>Whether a Remade may drag them off: nothing dragged them and let go a moment ago.</summary>
    public bool MayDrag(EntityUid victim)
    {
        return !TryComp<WGRemadeHeldComponent>(victim, out var held) || _timing.CurTime >= held.NoDragUntil;
    }

    /// <summary>A Remade dragged them and let go: they are left where they lie for a while.</summary>
    public void MarkDelivered(EntityUid victim, float seconds)
    {
        if (TerminatingOrDeleted(victim) || !HasComp<MobStateComponent>(victim))
            return;

        EnsureComp<WGRemadeHeldComponent>(victim).NoDragUntil = _timing.CurTime + TimeSpan.FromSeconds(seconds);
    }

    /// <summary>Whether a Remade other than this one has them pinned or is clinging to them.</summary>
    public bool HeldByAnother(EntityUid victim, EntityUid feeder)
    {
        if (!TryComp<WGRemadeHeldComponent>(victim, out var held))
            return false;

        if (held.Pin is { } pin && pin != feeder)
            return true;

        foreach (var rider in held.Riders.Keys)
        {
            if (rider != feeder)
                return true;
        }

        return false;
    }

    /// <summary>
    /// A Remade takes a bite out of someone: the damage, bleeding, their blood on the floor, and a line for them and for
    /// whoever is watching. A bite never takes a limb; the swarm does that.
    /// </summary>
    public void Feed(EntityUid feeder, EntityUid victim, DamageSpecifier damage, float bleed, SoundSpecifier? sound, LocId text)
    {
        if (TerminatingOrDeleted(victim) || _mobState.IsDead(victim))
            return;

        Struck(victim, feeder);

        _damageable.TryChangeDamage(victim, new DamageSpecifier(damage), origin: feeder, canSever: false);
        Bleed(victim, bleed, 2f);
        _audio.PlayPvs(sound, victim);
        Flinch(victim, feeder, 0.5f);
        var line = Loc.GetString(text, ("mob", feeder), ("target", victim));
        _popup.PopupEntity(line, victim, PopupType.MediumCaution);
    }

    private void UpdateFeeding(Entity<WGRemadeHeldComponent> ent, TimeSpan now)
    {
        var held = ent.Comp;
        if (now < held.NextTear || _mobState.IsDead(ent))
            return;

        var helpless = now < held.HelplessUntil && _mobState.IsCritical(ent);
        if (held.Pin == null && !helpless)
            return;

        TearIfSwarmed(ent, helpless);
    }

    /// <summary>Tears a piece off a victim if enough of the swarm is in reach of them. Returns whether it did.</summary>
    private bool TearIfSwarmed(Entity<WGRemadeHeldComponent> ent, bool helpless)
    {
        var now = _timing.CurTime;
        var held = ent.Comp;
        held.NextTear = now + TearRecheck;
        var at = _transform.GetMapCoordinates(ent);
        _feeders.Clear();
        _lookup.GetEntitiesInRange(at, FeederSearch, _feeders);
        Entity<WGRemadeFeederComponent>? first = null;
        var count = 0;
        foreach (var feeder in _feeders)
        {
            if (feeder.Owner == ent.Owner
                || _mobState.IsDead(feeder)
                || Vector2.Distance(_transform.GetMapCoordinates(feeder).Position, at.Position) > feeder.Comp.Reach)
            {
                continue;
            }

            count++;
            // The one that has them pinned sets the pace, if there is one.
            if (first == null || feeder.Owner == held.Pin)
                first = feeder;
        }

        if (first is not { } lead || count < (helpless ? lead.Comp.TearPackHelpless : lead.Comp.TearPack))
            return false;

        held.NextTear = now + TimeSpan.FromSeconds(lead.Comp.TearEvery);
        Tear(ent, lead);
        return true;
    }

    /// <summary>
    /// Rips a limb off a victim and throws it aside. One the Remade have had their share of, or with none left to lose,
    /// is opened up instead.
    /// </summary>
    public void Tear(Entity<WGRemadeHeldComponent> ent, Entity<WGRemadeFeederComponent> feeder)
    {
        var victim = ent.Owner;
        ent.Comp.Tears++;
        Struck(victim, feeder);
        var torn = TakeLimb(victim);
        var comp = feeder.Comp;
        _damageable.TryChangeDamage(victim, new DamageSpecifier(comp.TearDamage), origin: feeder, canSever: false);
        Bleed(victim, comp.TearBleed, comp.TearBlood);
        _audio.PlayPvs(comp.TearSound, victim);
        // Every tear gets a scream, whenever the last one was.
        ent.Comp.NextScream = TimeSpan.Zero;
        Flinch(victim, feeder, 1.2f);

        if (torn is { } piece && !TerminatingOrDeleted(piece))
        {
            _throwing.TryThrow(piece, _random.NextAngle().ToVec() * _random.NextFloat(1f, 2.5f), 5f, pushbackRatio: 0f, recoil: false);
            _popup.PopupEntity(Loc.GetString("wg-remade-tear-limb", ("target", victim), ("part", piece)), victim, PopupType.LargeCaution);
            _adminLog.Add(LogType.Gib, LogImpact.Medium, $"Remade tore {ToPrettyString(piece):part} off {ToPrettyString(victim):victim}");
        }
        else
        {
            _popup.PopupEntity(Loc.GetString("wg-remade-tear-flesh", ("target", victim)), victim, PopupType.LargeCaution);
        }
    }

    /// <summary>Adds bleeding and takes some of the victim's blood, which the bloodstream spills under them.</summary>
    private void Bleed(EntityUid victim, float bleed, float units)
    {
        if (!TryComp<BloodstreamComponent>(victim, out var blood))
            return;

        if (bleed > 0f)
            _bloodstream.TryModifyBleedAmount(victim, bleed, blood);

        if (units > 0f)
            _bloodstream.TryModifyBloodLevel(victim, -FixedPoint2.New(units), blood);
    }

    /// <summary>Kicks the victim's view away from what bit them and makes them cry out, not more than once in a while.</summary>
    private void Flinch(EntityUid victim, EntityUid from, float strength)
    {
        var offset = _transform.GetWorldPosition(victim) - _transform.GetWorldPosition(from);
        _recoil.KickCamera(victim, (offset.LengthSquared() > 0.01f ? offset.Normalized() : Vector2.UnitY) * strength);
        if (TryComp<WGRemadeHeldComponent>(victim, out var held))
            Scream((victim, held));
    }

    private void Scream(Entity<WGRemadeHeldComponent> ent)
    {
        var now = _timing.CurTime;
        if (now < ent.Comp.NextScream || !_mobState.IsAlive(ent))
            return;

        ent.Comp.NextScream = now + ScreamGap;
        _chat.TryEmoteWithoutChat(ent, "Scream");
    }
}
