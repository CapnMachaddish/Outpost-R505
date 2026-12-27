#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.Server._Mono.Cleanup;
using Content.Server.Atmos.EntitySystems;
using Content.Shared._Mono.Weapons.Ranged.Overheat;
using Content.Shared._Shitmed.Targeting;
using Content.Shared._WG.BalanceClasses;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.MeleeCombat;
using Content.Shared._WG.Wolfmed.CCVar;
using Content.Shared._WG.Wolfmed.Consciousness;
using Content.Shared.Atmos;
using Content.Shared.CCVar;
using Content.Shared.CombatMode;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Gravity;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Item.ItemToggle.Components;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Timing;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Ranged;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Weapons.Ranged.Systems;
using Content.Shared.Wieldable;
using Content.Shared.Wieldable.Components;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.BalanceClasses;

/// <summary>One way to use a melee weapon: an attack mode, and whether heavy blows are part of it.</summary>
public readonly record struct WGBalanceStyle(int Mode, bool Heavy);

/// <summary>One fight to stage, and what came of it.</summary>
public sealed class WGBalanceFight
{
    public required WGBalanceSubject Subject;
    public required WGBalanceSituationPrototype Situation;
    public WGBalanceStyle Style;
    public int Repeat;

    /// <summary>
    /// Seconds until the last target was down in any way, a knockout by stamina included. If it never was, worked out from
    /// how far it got.
    /// </summary>
    public float Seconds;

    /// <summary>The same by injury alone. The fight goes on after a knockout to find out.</summary>
    public float InjurySeconds;

    /// <summary>Swings or shots that came off.</summary>
    public int Attacks;

    /// <summary>Why there is no result.</summary>
    public string? Fault;
}

/// <summary>
/// Stages fights between a scripted fighter and a target that doesn't fight back, many at once, with the game's own
/// systems. The fighter plays plainly: it takes the weapon in both hands if it can, swings or fires as fast as the
/// rules let it, aims at the torso and reloads in a player's time.
/// </summary>
public sealed class WGBalanceArena
{
    /// <summary>Seconds a fighter needs to see the target and act, part of every measured time. It keeps a single
    /// deadly shot from counting as endlessly strong.</summary>
    private const float Reaction = 0.5f;

    /// <summary>Seconds between spawning and the first blow, for bodies to settle and weapons to come up.</summary>
    private const float Settle = 1f;

    /// <summary>Longest a weapon may take to get ready.</summary>
    private const float SettleLimit = 5f;

    /// <summary>Fastest a hand clicks a trigger that fires once a click.</summary>
    private const float ClickSeconds = 0.15f;

    /// <summary>Seconds of a silent gun before the fighter gives up on it.</summary>
    private const float SilentSeconds = 6f;

    /// <summary>The least progress that counts, so a hopeless weapon still has a time.</summary>
    private const float LeastShare = 0.01f;

    /// <summary>The fault of a gun that arrives empty.</summary>
    public const string NoAmmunition = "comes without ammunition";

    private const float ArmsLength = 1f;
    private const float LaneGap = 45f;
    private const int LaneLength = 24;

    private readonly TestPair _pair;
    private readonly IEntityManager _entities;
    private readonly IGameTiming _timing;
    private readonly IRobustRandom _random;
    private readonly IPrototypeManager _prototypes;
    private readonly SharedTransformSystem _transform;
    private readonly SharedMapSystem _maps;
    private readonly SharedHandsSystem _hands;
    private readonly SharedMeleeWeaponSystem _melee;
    private readonly WGMeleeCombatSystem _combat;
    private readonly SharedGunSystem _guns;
    private readonly SharedWieldableSystem _wield;
    private readonly SharedInteractionSystem _interaction;
    private readonly SharedCombatModeSystem _combatMode;
    private readonly SharedContainerSystem _containers;
    private readonly InventorySystem _inventory;
    private readonly UseDelaySystem _delays;
    private readonly ItemToggleSystem _toggle;
    private readonly MobStateSystem _mobState;
    private readonly MobThresholdSystem _thresholds;
    private readonly List<Lane> _lanes = new();
    private readonly HashSet<EntityUid> _grids = new();
    private EntityUid _map;

    public WGBalanceArena(TestPair pair)
    {
        _pair = pair;
        var server = pair.Server;
        _entities = server.EntMan;
        _prototypes = server.ProtoMan;
        _timing = server.ResolveDependency<IGameTiming>();
        _random = server.ResolveDependency<IRobustRandom>();
        _transform = server.System<SharedTransformSystem>();
        _maps = server.System<SharedMapSystem>();
        _hands = server.System<SharedHandsSystem>();
        _melee = server.System<SharedMeleeWeaponSystem>();
        _combat = server.System<WGMeleeCombatSystem>();
        _guns = server.System<SharedGunSystem>();
        _wield = server.System<SharedWieldableSystem>();
        _interaction = server.System<SharedInteractionSystem>();
        _combatMode = server.System<SharedCombatModeSystem>();
        _containers = server.System<SharedContainerSystem>();
        _inventory = server.System<InventorySystem>();
        _delays = server.System<UseDelaySystem>();
        _toggle = server.System<ItemToggleSystem>();
        _mobState = server.System<MobStateSystem>();
        _thresholds = server.System<MobThresholdSystem>();
    }

    /// <summary>A strip of floor of its own for each fight, far enough apart that no shot of one reaches the next.</summary>
    public async Task Build(int lanes)
    {
        var data = await _pair.CreateTestMap();
        await _pair.Server.WaitPost(() =>
        {
            // Nobody is watching, and a body nobody watches would stop bleeding.
            _pair.Server.CfgMan.SetCVar(WolfmedCVars.OffPlanetDormancy, false);
            // Whatever a weapon calls up stands still.
            _pair.Server.CfgMan.SetCVar(CCVars.NPCEnabled, false);
            _pair.Server.CfgMan.SetCVar(NumobCVars.NumobEnabled, false);
            _map = data.MapUid;
            _grids.Add(data.Grid.Owner);
            var air = new GasMixture(Atmospherics.CellVolume) { Temperature = Atmospherics.T20C };
            air.AdjustMoles(Gas.Oxygen, Atmospherics.OxygenMolesStandard);
            air.AdjustMoles(Gas.Nitrogen, Atmospherics.NitrogenMolesStandard);
            _pair.Server.System<AtmosphereSystem>().SetMapAtmosphere(_map, false, air);
            for (var i = 0; i < lanes; i++)
            {
                var grid = _maps.CreateGridEntity(data.MapId);
                _transform.SetWorldPosition(grid.Owner, new Vector2(100f, (i + 1) * LaneGap));
                for (var x = -2; x <= LaneLength; x++)
                {
                    for (var y = -2; y <= 2; y++)
                    {
                        _maps.SetTile(grid.Owner, grid.Comp, new Vector2i(x, y), data.Tile.Tile);
                    }
                }

                _entities.EnsureComponent<CleanupImmuneComponent>(grid.Owner);
                _grids.Add(grid.Owner);
                _lanes.Add(new Lane { Grid = grid.Owner });
            }
        });
        await _pair.Server.WaitRunTicks(5);
    }

    /// <summary>The ways a weapon can be used, so the arena can find out which one pays.</summary>
    public List<WGBalanceStyle> Styles(WGBalanceSubject subject)
    {
        var styles = new List<WGBalanceStyle>();
        if (subject.Group.Use == WGBalanceUse.Gun)
        {
            styles.Add(default);
            return styles;
        }

        EntityUid weapon;
        try
        {
            weapon = _entities.SpawnAttachedTo(subject.First, At(_lanes[0], 0, 0));
        }
        catch (Exception)
        {
            // It can't even be spawned; the fight that tries says so.
            styles.Add(default);
            return styles;
        }

        var modes = _combat.GetModes(weapon, weapon);
        var wide = _entities.GetComponent<MeleeWeaponComponent>(weapon).CanWideSwing;
        for (var i = 0; i < Math.Max(modes.Count, 1); i++)
        {
            var heavyOnly = modes.Count > 0 && _prototypes.Index(modes[i]).HeavyOnly;
            if (!heavyOnly || !wide)
                styles.Add(new WGBalanceStyle(i, false));
            if (wide)
                styles.Add(new WGBalanceStyle(i, true));
        }

        _entities.DeleteEntity(weapon);
        return styles;
    }

    /// <summary>Stages every fight and fills in what came of it.</summary>
    public async Task Run(IEnumerable<WGBalanceFight> fights)
    {
        var queue = new Queue<WGBalanceFight>(fights);
        var busy = true;
        var tick = 0;
        while (busy)
        {
            await _pair.Server.WaitPost(() =>
            {
                busy = false;
                foreach (var lane in _lanes)
                {
                    Step(lane, queue);
                    busy |= lane.Fight != null;
                }

                if (++tick % 900 == 0)
                    Sweep();
            });

            try
            {
                await _pair.Server.WaitRunTicks(1);
            }
            catch (Exception)
            {
                TestContext.Out.WriteLine("The server failed during: " + string.Join(", ", _lanes.Where(l => l.Fight != null)
                    .Select(l => $"{l.Fight!.Subject.First} in {l.Fight.Situation.ID}").Distinct()));
                throw;
            }
        }
    }

    /// <summary>Clears what flew off the strips.</summary>
    private void Sweep()
    {
        var children = _entities.GetComponent<TransformComponent>(_map).ChildEnumerator;
        var stray = new List<EntityUid>();
        while (children.MoveNext(out var child))
        {
            if (!_grids.Contains(child) && !_entities.HasComponent<MapGridComponent>(child))
                stray.Add(child);
        }

        stray.ForEach(s => _entities.DeleteEntity(s));
    }

    private void Step(Lane lane, Queue<WGBalanceFight> queue)
    {
        if (lane.Fight == null)
        {
            if (!queue.TryDequeue(out var next))
                return;
            lane.Fight = next;
            // The same fight rolls the same dice, whatever happens in the lanes beside it.
            lane.Seed = HashCode(next.Subject.First.Id, next.Situation.ID, next.Style.Mode, next.Repeat);
        }

        var fight = lane.Fight;
        _random.SetSeed(lane.Seed++);
        try
        {
            switch (lane.Stage)
            {
                case Stage.Empty:
                    Prepare(lane, fight);
                    lane.Stage = Stage.Settling;
                    lane.Since = _timing.CurTime;
                    break;
                case Stage.Settling:
                    var ready = MakeReady(lane, fight);
                    var waited = (float) (_timing.CurTime - lane.Since).TotalSeconds;
                    if (waited < Settle || !ready && waited < SettleLimit)
                        break;
                    lane.Stage = Stage.Fighting;
                    lane.Since = _timing.CurTime;
                    lane.LastShot = _timing.CurTime;
                    Attack(lane, fight);
                    break;
                case Stage.Fighting:
                    if (Judge(lane, fight))
                        Clear(lane);
                    else
                        Attack(lane, fight);
                    break;
            }
        }
        catch (Exception e)
        {
            fight.Fault = $"{e.GetType().Name}: {e.Message}";
            Clear(lane);
        }
    }

    /// <summary>A hash that is the same on every run, unlike .NET's own for text.</summary>
    private static int HashCode(string item, string situation, int mode, int repeat)
    {
        var hash = 17;
        foreach (var c in item + situation)
        {
            hash = unchecked(hash * 31 + c);
        }

        return unchecked((hash * 31 + mode) * 31 + repeat * 100003) & 0x3fffffff;
    }

    #region Setup

    private void Prepare(Lane lane, WGBalanceFight fight)
    {
        SetGravity(lane, fight.Situation.Gravity);
        if (fight.Situation.Light && lane.Lamp is not { Valid: true })
            lane.Lamp = _entities.SpawnAttachedTo("WGBalanceLamp", At(lane, 1, 2));
        else if (!fight.Situation.Light && lane.Lamp is { Valid: true })
        {
            _entities.DeleteEntity(lane.Lamp);
            lane.Lamp = default;
        }

        // A fighter that is hurt, tied up or has fought a while makes way for a fresh one.
        if (!Fit(lane.Fighter) || lane.FighterProto != fight.Subject.Fighter || ++lane.FighterFights > 30)
        {
            _entities.DeleteEntity(lane.Fighter);
            lane.Fighter = _entities.SpawnAttachedTo(fight.Subject.Fighter, At(lane, 0, 0));
            lane.FighterProto = fight.Subject.Fighter;
            lane.FighterFights = 0;
            _entities.EnsureComponent<TargetingComponent>(lane.Fighter).Target = TargetBodyPart.Torso;
        }

        if (_entities.TryGetComponent<StaminaComponent>(lane.Fighter, out var stamina))
        {
            stamina.StaminaDamage = 0f;
            stamina.Critical = false;
        }

        _combatMode.SetInCombatMode(lane.Fighter, true);

        var distance = fight.Subject.Group.Use == WGBalanceUse.Melee ? ArmsLength : fight.Situation.Distance;
        lane.Targets.Clear();
        for (var i = 0; i < fight.Situation.Targets; i++)
        {
            var side = i - (fight.Situation.Targets - 1) / 2f;
            // Side by side across the line of fire, bent a little so that each stands at the same distance.
            var angle = side * 0.75f / distance;
            var spot = At(lane, distance * MathF.Cos(angle), distance * MathF.Sin(angle));
            var target = _entities.SpawnAttachedTo(fight.Situation.Target, spot);
            lane.Targets.Add(new Target { Uid = target, Spot = spot });
            _transform.SetWorldRotation(target, new Vector2(-1f, 0f).ToWorldAngle());
            foreach (var (slot, armor) in fight.Situation.Armor)
            {
                if (!_inventory.TryEquip(target, _entities.SpawnAttachedTo(armor, spot), slot, silent: true, force: true))
                    throw new InvalidOperationException($"{armor} did not fit in {slot}");
            }

            // It stands its ground, so blunt blows only wind it, as they do anyone who is fighting.
            if (_entities.HasComponent<CombatModeComponent>(target))
                _combatMode.SetInCombatMode(target, true);
        }

        TakeWeapon(lane, fight);
    }

    private void TakeWeapon(Lane lane, WGBalanceFight fight)
    {
        var heat = _entities.TryGetComponent<GunOverheatComponent>(lane.Weapon, out var old) ? old.Heat : 0f;
        _entities.DeleteEntity(lane.Weapon);
        lane.Weapon = _entities.SpawnAttachedTo(fight.Subject.First, At(lane, 0, 0));
        // A pipe comes laid.
        if (_entities.GetComponent<TransformComponent>(lane.Weapon) is { Anchored: true } laid)
            _transform.Unanchor(lane.Weapon, laid);
        // The magazine is new, the barrel isn't.
        if (_entities.TryGetComponent<GunOverheatComponent>(lane.Weapon, out var barrel))
            barrel.Heat = heat;

        if (_entities.TryGetComponent<MeleeWeaponComponent>(lane.Weapon, out var melee) && melee.MustBeEquippedToUse)
        {
            if (!_inventory.TryEquip(lane.Fighter, lane.Weapon, "gloves", silent: true, force: true))
                throw new InvalidOperationException("could not be worn");
        }
        else if (!_hands.TryPickupAnyHand(lane.Fighter, lane.Weapon, checkActionBlocker: false, animate: false))
            throw new InvalidOperationException("could not be picked up");

        if (_hands.IsHolding(lane.Fighter, lane.Weapon, out var hand) && hand != null)
            _hands.TrySetActiveHand(lane.Fighter, hand.Name);

        if (fight.Subject.Group.Use == WGBalanceUse.Melee)
        {
            for (var i = 0; i < fight.Style.Mode; i++)
            {
                _combat.CycleMode(lane.Fighter);
            }
        }
        else
        {
            var gun = _entities.GetComponent<GunComponent>(lane.Weapon);
            foreach (var mode in new[] { SelectiveFire.FullAuto, SelectiveFire.Burst, SelectiveFire.SemiAuto })
            {
                if ((gun.AvailableModes & mode) == 0)
                    continue;
                gun.SelectedMode = mode;
                break;
            }
        }
    }

    /// <summary>Takes the weapon in both hands, switches it on and racks it, as far as it can be done yet.</summary>
    private bool MakeReady(Lane lane, WGBalanceFight fight)
    {
        Face(lane);
        var weapon = lane.Weapon;
        var ready = true;
        if (_entities.TryGetComponent<WieldableComponent>(weapon, out var grip) && !grip.Wielded &&
            !_wield.TryWield(weapon, grip, lane.Fighter))
            ready = false;

        if (_entities.HasComponent<ItemToggleComponent>(weapon) && !_toggle.IsActivated(weapon) &&
            !_toggle.TryActivate(weapon, lane.Fighter))
            ready = false;

        if (fight.Subject.Group.Use == WGBalanceUse.Melee)
            return ready && _entities.GetComponent<MeleeWeaponComponent>(weapon).NextAttack <= _timing.CurTime;

        if (_entities.TryGetComponent<ChamberMagazineAmmoProviderComponent>(weapon, out var chamber))
        {
            if (chamber.BoltClosed == false)
                _guns.SetBoltClosed(weapon, chamber, true, lane.Fighter);
            if (!_containers.TryGetContainer(weapon, "gun_chamber", out var slot) || slot.ContainedEntities.Count == 0)
                _interaction.UseInHandInteraction(lane.Fighter, weapon);
        }

        return ready && _entities.GetComponent<GunComponent>(weapon).NextFire <= _timing.CurTime;
    }

    private bool Fit(EntityUid fighter)
    {
        return fighter.Valid && _entities.EntityExists(fighter) && _mobState.IsAlive(fighter) &&
               !_hands.EnumerateHeld(fighter).Any() &&
               _entities.GetComponent<DamageableComponent>(fighter).TotalDamage <= 0 &&
               (!_entities.TryGetComponent<WolfmedConsciousnessComponent>(fighter, out var mind) ||
                mind.State == WolfmedConsciousness.Up);
    }

    /// <summary>Everything on the strip but the fighter and the lamp goes.</summary>
    private void Clear(Lane lane)
    {
        _entities.DeleteEntity(lane.Weapon);
        lane.Weapon = default;
        var children = _entities.GetComponent<TransformComponent>(lane.Grid).ChildEnumerator;
        var leftovers = new List<EntityUid>();
        while (children.MoveNext(out var child))
        {
            if (child != lane.Fighter && child != lane.Lamp)
                leftovers.Add(child);
        }

        leftovers.ForEach(l => _entities.DeleteEntity(l));
        lane.Targets.Clear();
        lane.Fight = null;
        lane.Stage = Stage.Empty;
        lane.ReloadedAt = null;
        lane.NextClick = default;
        lane.NextRack = default;
        lane.Racking = false;
    }

    private void SetGravity(Lane lane, bool on)
    {
        var gravity = _entities.EnsureComponent<GravityComponent>(lane.Grid);
        if (gravity.Enabled == on && gravity.Inherent == on)
            return;
        gravity.Enabled = on;
        gravity.Inherent = on;
        _entities.Dirty(lane.Grid, gravity);
    }

    private EntityCoordinates At(Lane lane, float x, float y) => new(lane.Grid, new Vector2(x + 0.5f, y + 0.5f));

    #endregion

    #region Fighting

    /// <summary>The first target still up, then the first only knocked out.</summary>
    private Target Next(Lane lane) => lane.Targets.Find(t => !t.Down) ?? lane.Targets.Find(t => !t.Injured) ?? lane.Targets[^1];

    private void Face(Lane lane)
    {
        var toward = Next(lane).Spot.Position - At(lane, 0, 0).Position;
        _transform.SetWorldRotation(lane.Fighter, toward.ToWorldAngle());
    }

    private void Attack(Lane lane, WGBalanceFight fight)
    {
        // A heavy blow's step and a shot's kick would walk the two out of place.
        Hold(lane.Fighter, At(lane, 0, 0));
        foreach (var target in lane.Targets)
        {
            if (!target.Injured && !fight.Situation.Wall)
                Hold(target.Uid, target.Spot);
        }

        Face(lane);
        if (fight.Subject.Group.Use == WGBalanceUse.Melee)
            Swing(lane, fight);
        else
            Shoot(lane, fight);
    }

    private void Hold(EntityUid uid, EntityCoordinates spot)
    {
        if (_entities.Deleted(uid))
            return;
        var xform = _entities.GetComponent<TransformComponent>(uid);
        if (xform.ParentUid != spot.EntityId || (xform.LocalPosition - spot.Position).LengthSquared() > 0.04f)
            _transform.SetCoordinates(uid, spot);
    }

    private void Swing(Lane lane, WGBalanceFight fight)
    {
        var (fighter, weapon) = (lane.Fighter, lane.Weapon);
        var melee = _entities.GetComponent<MeleeWeaponComponent>(weapon);
        var fighting = _entities.GetComponent<WGMeleeCombatantComponent>(fighter);
        var target = Next(lane);
        if (_entities.TryGetComponent<WieldableComponent>(weapon, out var grip) && !grip.Wielded)
            _wield.TryWield(weapon, grip, fighter);

        if (fighting.WindupWeapon != null)
        {
            if (_timing.CurTime < fighting.WindupEnd)
                return;

            var position = _transform.GetWorldPosition(fighter);
            var direction = _transform.GetWorldPosition(target.Uid) - position;
            var hit = _melee.ArcRayCast(position, direction.ToWorldAngle(), _combat.SwingAngle(fighter, weapon, melee.Angle),
                _combat.SwingRange(fighter, weapon, melee.Range), _entities.GetComponent<TransformComponent>(fighter).MapID, fighter);
            // By UID, so a full cleave takes the same five on every run.
            if (_melee.AttemptHeavyAttack(fighter, weapon, melee, hit.Order().ToList(), target.Spot))
                fight.Attacks++;
            return;
        }

        if (melee.NextAttack > _timing.CurTime || fight.Style.Heavy && _combat.TryStartWindup(fighter, weapon))
            return;

        if (_melee.AttemptLightAttack(fighter, weapon, melee, target.Uid))
            fight.Attacks++;
    }

    private void Shoot(Lane lane, WGBalanceFight fight)
    {
        var now = _timing.CurTime;
        if (lane.ReloadedAt is { } reloaded)
        {
            if (now < reloaded)
                return;
            lane.ReloadedAt = null;
            lane.Racking = false;
            TakeWeapon(lane, fight);
        }

        // One that fires itself away, such as a single-use launcher, is picked up anew like any other reload.
        if (_entities.Deleted(lane.Weapon))
        {
            lane.ReloadedAt = now + TimeSpan.FromSeconds(fight.Subject.Group.MagazineSeconds);
            return;
        }

        var weapon = lane.Weapon;
        var gun = _entities.GetComponent<GunComponent>(weapon);
        if (_entities.TryGetComponent<WieldableComponent>(weapon, out var grip) && !grip.Wielded)
            _wield.TryWield(weapon, grip, lane.Fighter);
        if (gun.NextFire > now || gun.BurstActivated || now < lane.NextClick)
            return;

        if (lane.Racking)
        {
            // Some take a while between two pulls, a musket's rod 8 s. A reload hands over a new gun, so the wait is kept here.
            if (now < lane.NextRack)
                return;
            if (_delays.TryGetDelayInfo(weapon, out var delay))
                lane.NextRack = now + delay.Length;
            _interaction.UseInHandInteraction(lane.Fighter, weapon, checkUseDelay: false);
            lane.Racking = false;
            lane.NextClick = now + TimeSpan.FromSeconds(ClickSeconds);
            return;
        }

        if (Empty(weapon))
        {
            if (fight.Attacks == 0)
            {
                fight.Fault = NoAmmunition;
                return;
            }

            if (ReloadSeconds(weapon, fight.Subject.Group) is { } seconds)
                lane.ReloadedAt = now + TimeSpan.FromSeconds(seconds);
            return;
        }

        var last = gun.LastFire;
        var target = Next(lane);
        _guns.AttemptShoot(lane.Fighter, weapon, gun, target.Spot, target.Uid);
        if (gun.SelectedMode == SelectiveFire.SemiAuto)
            lane.NextClick = now + TimeSpan.FromSeconds(ClickSeconds);

        if (gun.LastFire != last)
        {
            fight.Attacks++;
            lane.LastShot = now;
            lane.Racking = !_entities.Deleted(weapon) &&
                           (_entities.TryGetComponent<ChamberMagazineAmmoProviderComponent>(weapon, out var chamber) && !chamber.AutoCycle ||
                            _entities.TryGetComponent<BallisticAmmoProviderComponent>(weapon, out var tube) && !tube.AutoCycle);
        }
        else if (now - lane.LastShot > TimeSpan.FromSeconds(1) && !lane.Racking && fight.Attacks == 0)
        {
            // Nothing in the chamber, perhaps: work the action once before trying again.
            lane.Racking = true;
            lane.NextClick = now + TimeSpan.FromSeconds(ClickSeconds);
        }
    }

    private bool Empty(EntityUid weapon)
    {
        var ammo = new GetAmmoCountEvent();
        _entities.EventBus.RaiseLocalEvent(weapon, ref ammo);
        return ammo.Capacity > 0 && Rounds(weapon) == 0;
    }

    /// <summary>Rounds left in a gun and its magazine.</summary>
    private int Rounds(EntityUid weapon)
    {
        if (_entities.Deleted(weapon))
            return 0;
        if (Bottomless(weapon) || _containers.TryGetContainer(weapon, "gun_magazine", out var slot) && slot.ContainedEntities.Any(Bottomless))
            return int.MaxValue;
        var ammo = new GetAmmoCountEvent();
        _entities.EventBus.RaiseLocalEvent(weapon, ref ammo);
        return ammo.Count;
    }

    private bool Bottomless(EntityUid uid)
    {
        return _entities.TryGetComponent<BallisticAmmoProviderComponent>(uid, out var ammo) && ammo.InfiniteUnspawned;
    }

    /// <summary>How long a player takes to load a gun again, or null for one that can't be reloaded in a fight.</summary>
    private float? ReloadSeconds(EntityUid weapon, WGBalanceGroupPrototype group)
    {
        if (_entities.HasComponent<MagazineAmmoProviderComponent>(weapon) ||
            _entities.HasComponent<ChamberMagazineAmmoProviderComponent>(weapon) ||
            _entities.HasComponent<RevolverAmmoProviderComponent>(weapon))
            return group.MagazineSeconds;
        if (_entities.TryGetComponent<BallisticAmmoProviderComponent>(weapon, out var tube))
            return tube.Capacity * (float) tube.FillDelay.TotalSeconds;
        return null;
    }

    #endregion

    #region Judging

    /// <summary>Whether the fight is over, and if so how it went.</summary>
    private bool Judge(Lane lane, WGBalanceFight fight)
    {
        if (fight.Fault != null)
            return true;

        var took = (float) (_timing.CurTime - lane.Since).TotalSeconds;
        foreach (var target in lane.Targets)
        {
            if (target.Injured)
                continue;
            var (any, injury) = Progress(target.Uid);
            target.Share = MathF.Max(target.Share, any);
            target.InjuryShare = MathF.Max(target.InjuryShare, injury);
            target.Down |= any >= 1f;
            target.Injured = injury >= 1f;
        }

        // Judged a tick after the blow that did it.
        var landed = MathF.Max(took - (float) _timing.TickPeriod.TotalSeconds, 0f) + Reaction;
        if (fight.Seconds <= 0f && lane.Targets.TrueForAll(t => t.Down))
            fight.Seconds = landed;
        if (lane.Targets.TrueForAll(t => t.Injured))
        {
            fight.InjurySeconds = landed;
            return true;
        }

        if (fight.Attacks == 0 && took > SilentSeconds)
        {
            fight.Fault = Rounds(lane.Weapon) == 0 ? NoAmmunition : "never got off a single attack";
            return true;
        }

        // A bottle or a dart is used up by its own blow: that was all it had in it.
        var gone = fight.Subject.Group.Use == WGBalanceUse.Melee && _entities.Deleted(lane.Weapon);
        if (took < fight.Situation.TimeLimit && !gone)
            return false;

        if (fight.Seconds <= 0f)
            fight.Seconds = Projected(fight, lane.Targets.Average(t => t.Share));
        fight.InjurySeconds = Projected(fight, lane.Targets.Average(t => t.InjuryShare));
        return true;
    }

    /// <summary>The seconds a target would have lasted, going by how far it was from falling at the time limit.</summary>
    private static float Projected(WGBalanceFight fight, float share)
    {
        return (fight.Situation.TimeLimit + Reaction) / Math.Clamp(share, LeastShare, 0.99f);
    }

    /// <summary>How far a target is from standing to down, 1 being down: in any way, and by injury alone.</summary>
    private (float Any, float Injury) Progress(EntityUid uid)
    {
        if (_entities.Deleted(uid))
            return (1f, 1f);

        var injury = Injury(uid);
        if (!_entities.TryGetComponent<StaminaComponent>(uid, out var stamina))
            return (injury, injury);

        var tired = stamina.Critical ? 1f : MathF.Min(stamina.StaminaDamage / stamina.CritThreshold, 0.99f);
        return (MathF.Max(tired, injury), injury);
    }

    private float Injury(EntityUid uid)
    {
        // People go down by pain, trauma or blood. DownLevel is the worst of those against its own line.
        if (_entities.TryGetComponent<WolfmedConsciousnessComponent>(uid, out var mind))
            return mind.State != WolfmedConsciousness.Up ? 1f : MathF.Min(mind.DownLevel, 0.99f);

        var damage = _entities.GetComponent<DamageableComponent>(uid).TotalDamage.Float();
        if (!_entities.HasComponent<MobStateComponent>(uid))
            return MathF.Min(damage / WallHealth, 0.99f);

        if (!_mobState.IsAlive(uid))
            return 1f;
        return _thresholds.TryGetIncapThreshold(uid, out var line) && line > 0
            ? MathF.Min(damage / line.Value.Float(), 0.99f)
            : 0f;
    }

    /// <summary>What the arena's wall takes, as in <c>arena.yml</c>.</summary>
    private const float WallHealth = 2750f;

    #endregion

    private enum Stage : byte
    {
        Empty,
        Settling,
        Fighting,
    }

    private sealed class Target
    {
        public EntityUid Uid;
        public EntityCoordinates Spot;
        public float Share;
        public float InjuryShare;
        public bool Down;
        public bool Injured;
    }

    private sealed class Lane
    {
        public EntityUid Grid;
        public EntityUid Lamp;
        public EntityUid Fighter;
        public EntProtoId FighterProto;
        public int FighterFights;
        public EntityUid Weapon;
        public readonly List<Target> Targets = new();
        public WGBalanceFight? Fight;
        public Stage Stage;
        public TimeSpan Since;
        public TimeSpan LastShot;
        public TimeSpan NextClick;
        public TimeSpan NextRack;
        public TimeSpan? ReloadedAt;
        public bool Racking;
        public int Seed;
    }
}
