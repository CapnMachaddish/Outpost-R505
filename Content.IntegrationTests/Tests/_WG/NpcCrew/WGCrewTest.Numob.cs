#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Server._WG.NpcCrew;
using Content.Server._WG.NpcCrew.Components;
using Content.Server._WG.NpcCrew.Systems;
using Content.Server._WG.NpcSquads;
using Content.Server._WG.Numob;
using Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators.Errands;
using Content.Server.Damage.Systems;
using Content.Server.NPC.Components;
using Content.Server.NPC.HTN;
using Content.Server.NPC.HTN.PrimitiveTasks;
using Content.Server.Zombies;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.NpcCrew;
using Content.Shared.CCVar;
using Content.Shared.Damage;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.NPC;
using Content.Shared.NPC.Systems;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Whitelist;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.NpcCrew;

public sealed partial class WGCrewTest
{
    /// <summary>Measure ten shots at a stationary target before a reload, including the pauses between bursts.</summary>
    [Test]
    public async Task CrewSustainedFire(
        [Values] WGCrewSkill skill,
        [Values("WeaponPistolMk58", "WeaponRifleLecter", "WeaponLaserGun", "WeaponLaserCarbine")] string weapon)
    {
        await AddAtmosphere();
        var deck = await CreateDeck(new Vector2(180, 0), 11, gravity: true);
        await StayAwake(async () =>
        {
            MobAimComponent aim = default!;
            NPCRangedCombatComponent ranged = default!;
            GunComponent gun = default!;
            await Server.WaitAssertion(() =>
            {
                FillCrewTestAir(deck);
                var shooter = ConvoyCrew(deck, WGCrewRoles.Deckhand, "range", new Vector2(2.5f, 5.5f));
                SetSkill(shooter, skill);
                var target = SEntMan.SpawnAtPosition(Hostile, new EntityCoordinates(deck, new Vector2(8.5f, 5.5f)));
                Server.System<GodmodeSystem>().EnableGodmode(target);
                var item = SEntMan.SpawnAtPosition(weapon, SEntMan.GetComponent<TransformComponent>(shooter).Coordinates);
                Assert.That(Server.System<SharedHandsSystem>().TryPickupAnyHand(shooter, item), Is.True);
                Server.System<MobInventorySystem>().Ready(shooter, item);
                gun = SEntMan.GetComponent<GunComponent>(item);
                SEntMan.EnsureComponent<ActiveNPCComponent>(shooter);
                ranged = SEntMan.EnsureComponent<NPCRangedCombatComponent>(shooter);
                ranged.Target = target;
                ranged.ShootDelay = 0;
                aim = SEntMan.GetComponent<MobAimComponent>(shooter);
                var profile = SkillTrait<MobAimComponent>(skill);
                Assert.That(aim.SemiAutoInterval, Is.EqualTo(profile.SemiAutoInterval));
                Assert.That(aim.BurstMin, Is.EqualTo(profile.BurstMin));
                Assert.That(aim.BurstMax, Is.EqualTo(profile.BurstMax));
                Assert.That(aim.PauseMin, Is.EqualTo(profile.PauseMin));
                Assert.That(aim.PauseMax, Is.EqualTo(profile.PauseMax));
                Assert.That(aim.RampTime, Is.EqualTo(profile.RampTime));
                aim.PauseUntil = STiming.CurTime + TimeSpan.FromSeconds(0.1);
            });

            await RunTicks(1);
            await Server.WaitAssertion(() =>
            {
                Assert.That(aim.Shots, Is.Zero);
                Assert.That(gun.NextFire, Is.GreaterThanOrEqualTo(aim.PauseUntil));
                Assert.That(ranged.ShootAccumulator, Is.GreaterThanOrEqualTo(ranged.ShootDelay),
                    "A cancelled shot must not restart semi-auto pacing.");
            });

            var shots = new List<int>();
            for (var tick = 1; tick <= Ticks(8) && shots.Count < 10; tick++)
            {
                await RunTicks(1);
                if (aim.Shots > shots.Count)
                    shots.Add(tick);
            }

            Assert.That(shots, Has.Count.EqualTo(10),
                $"{skill} {weapon} stopped firing ({ranged.Status}, next fire {gun.NextFire}, blocked {aim.BlockedAt}, focus {aim.Focus}).");
            var gaps = shots.Zip(shots.Skip(1), (a, b) => b - a).ToArray();
            var rate = (double) STiming.TickRate * gaps.Length / gaps.Sum();
            TestContext.Out.WriteLine($"{skill} {weapon} {rate:F2} shots/s, longest gap {(double) gaps.Max() / STiming.TickRate:F2}s");
            Assert.That(gaps.Max(), Is.LessThanOrEqualTo(Ticks(Math.Max(aim.PauseMax, 1f / gun.FireRateModified)) + 2));
            if (gun.SelectedMode == SelectiveFire.SemiAuto)
                Assert.That(gaps.Min(), Is.GreaterThanOrEqualTo(Ticks(aim.SemiAutoInterval) - 1));
        });
    }

    /// <summary>A squad shares an attacker's location, but only counts enemies its members can see.</summary>
    [Test]
    public async Task SquadSharesReportsWithoutClaimingSight()
    {
        var deck = await CreateDeck(new Vector2(220, 0), 7, gravity: true);
        await Server.WaitAssertion(() =>
        {
            var squads = Server.System<WGSquadSystem>();
            var squad = squads.Form(MapData.MapUid, "tsf");
            var lead = ConvoyCrew(deck, "WGCrewDeckhand", "patrol", new Vector2(1.5f));
            var mate = ConvoyCrew(deck, "WGCrewDeckhand", "patrol");
            squads.Join(squad, lead);
            squads.Join(squad, mate);
            var hostile = SEntMan.SpawnAtPosition(Hostile, new EntityCoordinates(deck, new Vector2(5.5f)));
            var hit = new DamageSpecifier { DamageDict = { ["Blunt"] = 10 } };
            Server.System<DamageableSystem>().TryChangeDamage(lead, hit, ignoreResistances: true, origin: hostile);
            Assert.That(Server.System<MobSensesSystem>().GetKnown(mate, hostile), Is.Not.Null);

            var senses = SEntMan.GetComponent<MobSensesComponent>(mate);
            senses.Hostile = hostile;
            senses.HostileVisible = false;
            squad.Comp.NextThink = TimeSpan.Zero;
            squads.Update(0);
            Assert.That(squad.Comp.EnemiesSeen, Is.Zero);

            senses.HostileVisible = true;
            squad.Comp.NextThink = TimeSpan.Zero;
            squads.Update(0);
            Assert.That(squad.Comp.EnemiesSeen, Is.EqualTo(1));
        });
    }

    /// <summary>Squad callouts have their own voice and cooldown even without a nearby listener.</summary>
    [TestCase(MobBarkKind.Reload, "reloading")]
    [TestCase(MobBarkKind.Dry, "empty")]
    [TestCase(MobBarkKind.FallBack, "hit")]
    public async Task SquadVoicesNumobActions(MobBarkKind kind, string line)
    {
        var deck = await CreateDeck(new Vector2(240, 0), 5, gravity: true);
        await Server.WaitAssertion(() =>
        {
            var squads = Server.System<WGSquadSystem>();
            var squad = squads.Form(MapData.MapUid, "tsf");
            var hand = ConvoyCrew(deck, "WGCrewDeckhand", "patrol");
            squads.Join(squad, hand);
            var barks = Server.System<MobBarkSystem>();
            Assert.That(barks.TryBark(hand, kind), Is.True);
            Assert.That(squad.Comp.Spoken.ContainsKey(line), Is.True);
            Assert.That(barks.TryBark(hand, kind), Is.False);
        });
    }

    /// <summary>A pirate crew with cover nearby answers an armed boarder and keeps fighting after the first burst.</summary>
    [Test]
    public async Task ReaversAnswerVisibleBoarder()
    {
        var deck = await CreateDeck(new Vector2(180, 0), 13, gravity: true);
        await StayAwake(async () =>
        {
            EntityUid attacker = default;
            var crew = new List<EntityUid>();
            var hit = new DamageSpecifier { DamageDict = { ["Blunt"] = 1 } };
            await Server.WaitAssertion(() =>
            {
                FillCrewTestAir(deck);
                var factions = Server.System<NpcFactionSystem>();
                foreach (var y in new[] { 1.5f, 4.5f, 8.5f, 11.5f })
                    SEntMan.SpawnAtPosition("WallSolid", new EntityCoordinates(deck, new Vector2(4.5f, y)));
                attacker = SEntMan.SpawnAtPosition("MobHuman", new EntityCoordinates(deck, new Vector2(8.5f, 6.5f)));
                Server.System<GodmodeSystem>().EnableGodmode(attacker);
                var item = SEntMan.SpawnAtPosition("WeaponPistolMk58", SEntMan.GetComponent<TransformComponent>(attacker).Coordinates);
                Assert.That(Server.System<SharedHandsSystem>().TryPickupAnyHand(attacker, item), Is.True);
                for (var i = 0; i < 5; i++)
                {
                    var uid = Server.System<WGCrewSystem>().SpawnCrewman(i < 3 ? WGCrewRoles.Deckhand : WGCrewRoles.Marine,
                        new EntityCoordinates(deck, new Vector2(5.5f, 4.5f + i)), "reavers",
                        i < 3 ? "WGCrewPirateHand" : "WGCrewPirateRifle", "WGMobCrewBodyHuman", profile: "WGCrewProfilePirate")!.Value;
                    factions.ClearFactions(uid);
                    factions.AddFaction(uid, "WGAshfallReavers");
                    crew.Add(uid);
                    Server.System<DamageableSystem>().TryChangeDamage(uid, hit, ignoreResistances: true, origin: attacker);
                }
            });

            MobAimComponent Aim(EntityUid uid) => SEntMan.GetComponent<MobAimComponent>(uid);
            bool Fired(EntityUid uid) => Aim(uid).BurstLeft > 0 || Aim(uid).PauseUntil > TimeSpan.Zero;
            string State() => string.Join("\n", crew.Select(Describe));

            await WaitUntil(() => crew.Count(Fired) >= 3, Ticks(4), State);
            var pauses = new Dictionary<EntityUid, TimeSpan>();
            await Server.WaitAssertion(() =>
            {
                foreach (var uid in crew)
                    pauses.Add(uid, Aim(uid).PauseUntil);

                foreach (var uid in crew.Where(uid => SEntMan.GetComponent<MobSensesComponent>(uid).HostileVisible))
                    Server.System<DamageableSystem>().TryChangeDamage(uid, hit, ignoreResistances: true, origin: attacker);
            });
            // Only a completed burst advances the pause.
            await WaitUntil(() => crew.Count(uid => Aim(uid).PauseUntil > pauses[uid]) >= 2, Ticks(8), State);
        });
    }

    /// <summary>A Reaver keeps firing at a visible boarder when a protected crewmate closes to melee range.</summary>
    [Test]
    public async Task ReaverResumesFireNearCrewmate()
    {
        await AddAtmosphere();
        var deck = await CreateDeck(new Vector2(180, 0), 15, gravity: true);
        await StayAwake(async () =>
        {
            EntityUid shooter = default, target = default, mate = default;
            var factions = Server.System<NpcFactionSystem>();
            await Server.WaitAssertion(() =>
            {
                FillCrewTestAir(deck);
                target = SEntMan.SpawnAtPosition("MobHuman", new EntityCoordinates(deck, new Vector2(10.5f, 6.5f)));
                Server.System<GodmodeSystem>().EnableGodmode(target);
                shooter = Server.System<WGCrewSystem>().SpawnCrewman(WGCrewRoles.Deckhand,
                    new EntityCoordinates(deck, new Vector2(4.5f, 6.5f)), "reavers",
                    "WGCrewPirateHand", "WGMobCrewBodyHuman", profile: "WGCrewProfilePirate")!.Value;
                // Count aimed shots only. Deliberate misses can land outside the melee safety radius.
                var aim = SEntMan.GetComponent<MobAimComponent>(shooter);
                aim.HitGap = 0f;
                aim.PressureRounds = 0;
                factions.ClearFactions(shooter);
                factions.AddFaction(shooter, "WGAshfallReavers");
                var hit = new DamageSpecifier { DamageDict = { ["Blunt"] = 1 } };
                Server.System<DamageableSystem>().TryChangeDamage(shooter, hit, ignoreResistances: true, origin: target);
            });

            int Shots() => SEntMan.GetComponent<MobAimComponent>(shooter).Shots;
            await WaitUntil(() => Shots() >= 2, Ticks(6), () => Describe(shooter));
            await Server.WaitAssertion(() =>
            {
                mate = ConvoyCrew(deck, WGCrewRoles.Deckhand, "reavers", new Vector2(10.5f, 7.1f));
                factions.ClearFactions(mate);
                factions.AddFaction(mate, "WGAshfallReavers");
                Assert.That(Server.System<WGCrewFriendlyFireSystem>().Protected(shooter, mate), Is.True);
            });
            await WaitUntil(() => SEntMan.GetComponent<MobAimComponent>(shooter).BlockedAt != TimeSpan.Zero,
                Ticks(6), () => Describe(shooter));
            var before = 0;
            await Server.WaitAssertion(() =>
            {
                before = Shots();
                Assert.That(SEntMan.GetComponent<MobSensesComponent>(shooter).HostileVisible, Is.True);
                var gun = SEntMan.GetComponent<MobInventoryComponent>(shooter).Drawn;
                Assert.That(gun, Is.Not.Null);
                Assert.That(Server.System<MobInventorySystem>().GetAmmo(gun!.Value), Is.Positive);
            });
            await WaitUntil(() => Shots() >= before + 4, Ticks(4),
                () => $"Shots went from {before} to {Shots()} with a protected crewmate beside the target. {Describe(shooter)}");
            await Server.WaitAssertion(() =>
                Assert.That(SEntMan.GetComponent<DamageableComponent>(mate).TotalDamage.Float(), Is.Zero));
        });
    }

    /// <summary>A blocked shooter can only rely on projectile protection for its own active crew.</summary>
    [Test]
    public async Task ReaverStillSparesOtherAllies()
    {
        var deck = await CreateDeck(new Vector2(180, 0), 15, gravity: true);
        await Server.WaitAssertion(() =>
        {
            var shooter = ConvoyCrew(deck, WGCrewRoles.Deckhand, "reavers", new Vector2(2.5f, 6.5f));
            var mate = ConvoyCrew(deck, WGCrewRoles.Deckhand, "reavers", new Vector2(10.5f, 7.5f));
            var senses = Server.System<MobSensesSystem>();
            var transform = Server.System<SharedTransformSystem>();
            var from = transform.GetMapCoordinates(shooter);
            var position = new EntityCoordinates(deck, new Vector2(10.5f, 6.5f));
            var to = transform.ToMapCoordinates(position);
            var aim = SEntMan.GetComponent<MobAimComponent>(shooter);
            bool Blocked(bool retry) => senses.AllyInFireLine(shooter, from, to, aim, 20f, checkPassThrough: retry);

            Assert.That(Blocked(false), Is.True, "Give the shooter time to reposition first.");
            Assert.That(Blocked(true), Is.False, "Its own crew is protected.");

            var target = SEntMan.SpawnAtPosition(Hostile, position);
            var weapon = SEntMan.SpawnAtPosition("WeaponPistolMk58", SEntMan.GetComponent<TransformComponent>(shooter).Coordinates);
            var gun = SEntMan.GetComponent<GunComponent>(weapon);
            gun.ShootCoordinates = position;
            gun.Target = target;
            SEntMan.EnsureComponent<ActiveNPCComponent>(shooter);
            var sight = SEntMan.GetComponent<MobSensesComponent>(shooter);
            sight.Hostile = target;
            sight.HostileVisible = true;
            aim.Target = target;
            aim.BlockedSince = STiming.CurTime - TimeSpan.FromSeconds(aim.FireLineMoveAfter);
            aim.BlockedAt = STiming.CurTime;

            bool Refused()
            {
                var shot = new ShotAttemptedEvent { User = shooter, Used = (weapon, gun) };
                SEntMan.EventBus.RaiseLocalEvent(shooter, ref shot);
                return shot.Cancelled;
            }

            Assert.That(Refused(), Is.False);
            var fired = new MobFiredEvent(gun);
            SEntMan.EventBus.RaiseLocalEvent(shooter, ref fired);
            Assert.That(aim.BlockedAt, Is.EqualTo(TimeSpan.Zero));
            Assert.That(Refused(), Is.False, "The follow-up shot must not wait for another reposition.");
            var morale = SEntMan.GetComponent<MobMoraleComponent>(mate);
            morale.State = MobMoraleState.Surrender;
            Assert.That(Refused(), Is.True, "Every follow-up shot must recheck the ally's protection.");
            Assert.That(Blocked(true), Is.True, "Surrendered allies still block shots.");
            morale.State = MobMoraleState.Steady;
            var ally = ConvoyCrew(deck, WGCrewRoles.Deckhand, "visitors", new Vector2(6.5f, 6.5f));
            Assert.That(Server.System<WGCrewSystem>().SameCrew(shooter, ally), Is.False);
            Assert.That(Blocked(true), Is.True, "Another crew in the line of fire still blocks the shot.");
        });
    }

    /// <summary>A cover wait ends when the boarder steps into view, and is respected while hidden.</summary>
    [Test]
    public async Task CrewCoverWaitEndsOnClearShot()
    {
        var deck = await CreateDeck(new Vector2(180, 0), 7, gravity: true);
        await Server.WaitAssertion(() =>
        {
            var hand = ConvoyCrew(deck, "WGCrewDeckhand", "cover", new Vector2(1.5f));
            Assert.That(SEntMan.GetComponent<MobCoverComponent>(hand).DuckOnSight, Is.False);
            var hostile = SEntMan.SpawnAtPosition(Hostile, new EntityCoordinates(deck, new Vector2(5.5f, 1.5f)));
            var inventory = Server.System<MobInventorySystem>();
            Assert.That(inventory.TryDraw(hand) && inventory.TryReady(hand), Is.True);
            var senses = SEntMan.GetComponent<MobSensesComponent>(hand);
            senses.Hostile = hostile;
            senses.HostileVisible = false;
            ProtoId<HTNCompoundPrototype> cover = "WGNumobCoverCompound";
            var wait = Server.ResolveDependency<IPrototypeManager>().Index(cover)
                .Branches.SelectMany(b => b.Tasks).OfType<HTNPrimitiveTask>().Select(t => t.Operator).OfType<MobWaitOperator>().Single();
            var board = SEntMan.GetComponent<HTNComponent>(hand).Blackboard;
            wait.Startup(board);
            Assert.That(wait.Update(board, 0), Is.EqualTo(HTNOperatorStatus.Continuing));
            senses.HostileVisible = true;
            Assert.That(wait.Update(board, 0), Is.EqualTo(HTNOperatorStatus.Finished));
            wait.TaskShutdown(board, HTNOperatorStatus.Finished);
        });
    }

    /// <summary>
    /// A crewman is a numob mob of the Crew family, on his own root, with no numob morale to make him run or give up,
    /// who sees hazards.
    /// </summary>
    [Test]
    public async Task CrewAreNumobMobs()
    {
        var deck = await CreateDeck(new Vector2(80, 0), 5, gravity: true);
        await Server.WaitAssertion(() =>
        {
            var hand = ConvoyCrew(deck, "WGCrewDeckhand", "reavers", new Vector2(1.5f));
            Assert.That(SEntMan.TryGetComponent<NumobComponent>(hand, out var numob), Is.True, "a crewman has no Numob");
            Assert.That(numob!.ActiveFamily?.Id, Is.EqualTo("Crew"));
            Assert.That(SEntMan.GetComponent<HTNComponent>(hand).RootTask.Task, Is.EqualTo("WGCrewCompound"));
            Assert.That(SEntMan.HasComponent<MobSensesComponent>(hand), Is.True, "the Crew traits were not applied");
            var morale = SEntMan.GetComponent<MobMoraleComponent>(hand);
            Assert.That(morale.FleeBelow + morale.RegroupBelow, Is.Zero, "numob morale may make crew flee or regroup");
            Assert.That(morale.CanSurrender, Is.False, "numob morale may make crew surrender");
            var squad = SEntMan.GetComponent<MobSquadComponent>(hand);
            Assert.That(squad.RetreatBelow + squad.RouteBelow, Is.Zero, "a crew's squad may retreat or rout");
            Assert.That(SEntMan.HasComponent<MobHazardComponent>(hand), Is.True, "crew don't see hazards");
            Assert.That(Server.System<MobCommandSystem>().CanCommand(hand), Is.True, "a crewman can't be commanded");
            var aim = SEntMan.GetComponent<MobAimComponent>(hand);
            Assert.That(aim.ReactionMax + aim.ReactionSpread, Is.Zero, "numob's aim adds a reaction to the crew skill's fire delay");
        });
    }

    /// <summary>
    /// A crewman's senses keep only the hostiles his own rules say to fight, and the one a command sends him after.
    /// </summary>
    [Test]
    public async Task CrewSensesFollowCrewRules()
    {
        var home = await CreateDeck(new Vector2(100, 0), 5, gravity: true);
        var near = await CreateDeck(new Vector2(100, 7), 5, gravity: true);
        await Server.WaitAssertion(() =>
        {
            var weapons = Server.System<WGCrewWeaponSystem>();
            var hand = ConvoyCrew(home, "WGCrewDeckhand", "reavers", new Vector2(1.5f, 4.5f));
            var outside = SEntMan.SpawnAtPosition(Hostile, new EntityCoordinates(near, new Vector2(1.5f, 0.5f)));
            Assert.That(weapons.CanEngage(hand, outside), Is.False, "Precondition: a crew starts nothing off its ship.");

            // The crew's rules answer numob's judgement of each hostile; the pass drops what they ignore.
            MobVerdict Judge()
            {
                var ev = new MobJudgeHostileEvent(hand, outside);
                SEntMan.EventBus.RaiseEvent(EventSource.Local, ref ev);
                return ev.Verdict;
            }

            Assert.That(Judge(), Is.EqualTo(MobVerdict.Ignore), "the crew's rules let him fight a hostile off his ship");

            SEntMan.EnsureComponent<WGCrewOnSightComponent>(home);
            Assert.That(weapons.CanEngage(hand, outside), Is.True, "Precondition: an on-sight hand fires on an enemy he sees.");
            Assert.That(Judge(), Is.EqualTo(MobVerdict.Engage), "the crew's rules drop a hostile the crewman fights");

            // An attack command's target joins the pass and is never judged.
            SEntMan.RemoveComponent<WGCrewOnSightComponent>(home);
            var commands = Server.System<MobCommandSystem>();
            Assert.That(commands.Command(hand, MobCommand.Attack(outside)), Is.True, "the attack command was refused");
            var args = new MobSenseHostilesEvent(new List<EntityUid>(), new List<MobKnownHostile>(), new HashSet<EntityUid>());
            SEntMan.EventBus.RaiseLocalEvent(hand, ref args);
            Assert.That(args.Hostiles, Does.Contain(outside), "the pass leaves out the target of an attack command");
            commands.Clear(hand);
        });
    }

    /// <summary>Crew spawned with the cvar off still get numob, as they have no other fight; other mobs spawned then are not converted.</summary>
    [Test]
    public async Task CrewKeepNumobWhenItIsOff()
    {
        var deck = await CreateDeck(new Vector2(160, 0), 5, gravity: true);
        await Server.WaitAssertion(() =>
        {
            // The switch is read as a mob spawns, so both spawn after it is turned off.
            var cfg = Server.ResolveDependency<IConfigurationManager>();
            cfg.SetCVar(NumobCVars.NumobEnabled, false);
            try
            {
                var hand = ConvoyCrew(deck, "WGCrewDeckhand", "reavers", new Vector2(1.5f));
                var cow = SEntMan.SpawnAtPosition("MobCow", new EntityCoordinates(deck, new Vector2(3.5f)));
                Assert.That(SEntMan.GetComponent<NumobComponent>(hand).ActiveFamily?.Id, Is.EqualTo("Crew"), "the crewman left numob");
                Assert.That(SEntMan.HasComponent<MobSensesComponent>(hand), Is.True, "the crewman lost his numob senses");
                Assert.That(SEntMan.TryGetComponent<NumobComponent>(cow, out var cowNumob) ? cowNumob.ActiveFamily : null,
                    Is.Null, "the cow got numob with it off");
                Assert.That(Server.System<NumobSystem>().Running, Is.True, "numob stopped running for the crew");
            }
            finally
            {
                cfg.SetCVar(NumobCVars.NumobEnabled, true);
            }
        });
    }

    /// <summary>A hostile the crewman knows of without seeing it stays in numob's memory where it was last known, not where it stands now.</summary>
    [Test]
    public async Task CrewRememberUnseenHostilesWhereLastKnown()
    {
        var home = await CreateDeck(new Vector2(140, 0), 5, gravity: true);
        var near = await CreateDeck(new Vector2(140, 7), 5, gravity: true);
        await Server.WaitAssertion(() =>
        {
            var hand = ConvoyCrew(home, "WGCrewDeckhand", "reavers", new Vector2(1.5f, 4.5f));
            var target = SEntMan.SpawnAtPosition(Hostile, new EntityCoordinates(near, new Vector2(1.5f, 0.5f)));
            var commands = Server.System<MobCommandSystem>();
            Assert.That(commands.Command(hand, MobCommand.Attack(target)), Is.True, "the attack command was refused");

            var xforms = Server.System<SharedTransformSystem>();
            var known = xforms.GetMapCoordinates(target).Position;
            xforms.SetCoordinates(target, new EntityCoordinates(near, new Vector2(3.5f, 2.5f)));
            var senses = SEntMan.GetComponent<MobSensesComponent>(hand);
            var args = new MobSenseHostilesEvent(new List<EntityUid>(), senses.Known, new HashSet<EntityUid>());
            SEntMan.EventBus.RaiseLocalEvent(hand, ref args);

            var entry = senses.Known.Find(known => known.Uid == target);
            Assert.That(entry, Is.Not.Null, "the target is not in numob's memory");
            Assert.That((xforms.ToMapCoordinates(entry!.Position).Position - known).Length(), Is.LessThan(0.01f),
                "numob tracks an unseen hostile's live position instead of where it was last known");
            commands.Clear(hand);
        });
    }

    /// <summary>
    /// A crewman goes through a closet's door after a hostile that struck him from inside, instead of stopping at the
    /// nearest wall hidden from it.
    /// </summary>
    [Test]
    public async Task CrewHuntThroughDoors()
    {
        var deck = await CreateDeck(new Vector2(160, 0), 11, gravity: true);
        EntityUid hand = default, hostile = default;
        await Server.WaitAssertion(() =>
        {
            FillCrewTestAir(deck);
            // A 4x4 closet in the far corner, its door on the side away from the crewman's straight line to it.
            for (var i = 6; i < 11; i++)
            {
                SEntMan.SpawnAtPosition("WallSolid", new EntityCoordinates(deck, new Vector2(i + 0.5f, 6.5f)));
                if (i != 9)
                    SEntMan.SpawnAtPosition("WallSolid", new EntityCoordinates(deck, new Vector2(6.5f, i + 0.5f)));
            }

            SEntMan.SpawnAtPosition(TestDock, new EntityCoordinates(deck, new Vector2(6.5f, 9.5f)));
            hand = Server.System<WGCrewSystem>().SpawnCrewman(WGCrewRoles.Deckhand,
                new EntityCoordinates(deck, new Vector2(4.5f, 1.5f)), "hunt")!.Value;
            hostile = SEntMan.SpawnAtPosition(Hostile, new EntityCoordinates(deck, new Vector2(9.5f, 7.5f)));
            Server.System<GodmodeSystem>().EnableGodmode(hostile);
            var xforms = Server.System<SharedTransformSystem>();
            Assert.That(Server.System<MobSensesSystem>().CanSee(xforms.GetMapCoordinates(hand), xforms.GetMapCoordinates(hostile)),
                Is.False, "the crewman sees into the closet");
            var punch = new DamageSpecifier { DamageDict = { ["Blunt"] = 5 } };
            Server.System<DamageableSystem>().TryChangeDamage(hand, punch, ignoreResistances: true, origin: hostile);
            Assert.That(Server.System<WGCrewWeaponSystem>().CanEngage(hand, hostile), Is.True, "the struck crewman won't go after the hostile");
        });

        await WaitUntil(() => SEntMan.GetComponent<MobSensesComponent>(hand) is { Hostile: { } seen, LastSeen.Ticks: > 0 } && seen == hostile,
            900, () => $"pos={SEntMan.GetComponent<TransformComponent>(hand).LocalPosition} btr={string.Join(",", SEntMan.GetComponent<HTNComponent>(hand).Plan?.BranchTraversalRecord ?? new())} order={Server.System<MobSquadSystem>().GetOrder(hand)} wait={Server.System<MobSquadSystem>().IsWaiting(hand)} counts={string.Join(" ", SEntMan.GetComponent<NumobComponent>(hand).Counts.Select(c => $"{c.Key}={c.Value}"))} {Describe(hand)}");
        await Server.WaitPost(() => SEntMan.GetComponent<HTNComponent>(hand).Enabled = false);
    }

    /// <summary>A new move given mid-walk takes over at once, though its plan runs through the same branches.</summary>
    [Test]
    public async Task NewMoveTakesOverMidWalk()
    {
        var deck = await CreateDeck(new Vector2(180, 0), 21, gravity: true);
        EntityUid cow = default;
        var east = new EntityCoordinates(deck, new Vector2(19.5f, 10.5f));
        var west = new EntityCoordinates(deck, new Vector2(1.5f, 10.5f));
        bool Heading(EntityCoordinates goal) => SEntMan.GetComponent<HTNComponent>(cow).Blackboard
            .TryGetValue<EntityCoordinates>("CommandCoordinates", out var at, SEntMan) && at == goal;

        await StayAwake(async () =>
        {
            await Server.WaitAssertion(() =>
            {
                FillCrewTestAir(deck);
                cow = SEntMan.SpawnAtPosition("MobCow", new EntityCoordinates(deck, new Vector2(10.5f)));
                SEntMan.EnsureComponent<NumobComponent>(cow);
                Assert.That(Server.System<MobCommandSystem>().Command(cow, MobCommand.MoveTo(east, 1f)), Is.True);
            });

            await WaitUntil(() => Heading(east), 300, () => "the cow never set out on the first move");
            await Server.WaitAssertion(() =>
                Assert.That(Server.System<MobCommandSystem>().Command(cow, MobCommand.MoveTo(west, 1f)), Is.True));
            await WaitUntil(() => Heading(west), 40, () => "the cow kept walking to the old point");
            await Server.WaitPost(() => SEntMan.GetComponent<HTNComponent>(cow).Enabled = false);
        });
    }

    /// <summary>A move to a point walled off from the mob fails instead of lasting forever.</summary>
    [Test]
    public async Task MoveToAWalledOffPointFails()
    {
        var deck = await CreateDeck(new Vector2(300, 0), 11, gravity: true);
        EntityUid cow = default;
        var shut = new EntityCoordinates(deck, new Vector2(8.5f, 8.5f));
        await StayAwake(async () =>
        {
            await Server.WaitAssertion(() =>
            {
                FillCrewTestAir(deck);
                for (var x = 7; x <= 9; x++)
                {
                    for (var y = 7; y <= 9; y++)
                    {
                        if (x != 8 || y != 8)
                            SEntMan.SpawnAtPosition("WallSolid", new EntityCoordinates(deck, new Vector2(x + 0.5f, y + 0.5f)));
                    }
                }

                cow = SEntMan.SpawnAtPosition("MobCow", new EntityCoordinates(deck, new Vector2(1.5f)));
                SEntMan.EnsureComponent<NumobComponent>(cow);
                Assert.That(Server.System<MobCommandSystem>().Command(cow, MobCommand.MoveTo(shut, 1f)), Is.True);
            });

            await WaitUntil(() => Server.System<MobCommandSystem>().Kind(cow) == MobCommandKind.None, 300,
                () => "the move to a walled-off point never ended");
            await Server.WaitAssertion(() =>
            {
                var xforms = Server.System<SharedTransformSystem>();
                var distance = (xforms.GetMapCoordinates(cow).Position - xforms.ToMapCoordinates(shut).Position).Length();
                Assert.That(distance, Is.GreaterThan(1.5f), "the cow got into the walled-off tile");
                SEntMan.GetComponent<HTNComponent>(cow).Enabled = false;
            });
        });
    }

    /// <summary>
    /// An attack command's target is the crewman's numob hostile though the crew's rules would not fight it, and
    /// numob drops it once the command is gone.
    /// </summary>
    [Test]
    public async Task WeaponSweepKeepsTheOrderedTarget()
    {
        var home = await CreateDeck(new Vector2(220, 0), 5, gravity: true);
        var near = await CreateDeck(new Vector2(220, 7), 5, gravity: true);
        EntityUid hand = default, outside = default;
        bool HasTarget() => SEntMan.GetComponent<MobSensesComponent>(hand).Hostile == outside;

        await StayAwake(async () =>
        {
            await Server.WaitAssertion(() =>
            {
                hand = ConvoyCrew(home, "WGCrewDeckhand", "reavers", new Vector2(1.5f, 4.5f));
                outside = SEntMan.SpawnAtPosition(Hostile, new EntityCoordinates(near, new Vector2(1.5f, 0.5f)));
                Assert.That(Server.System<WGCrewWeaponSystem>().CanEngage(hand, outside), Is.False,
                    "Precondition: a crew starts nothing off its ship.");

                // Only his senses run: his planning is off, so he stays put.
                SEntMan.GetComponent<HTNComponent>(hand).Enabled = false;
                Assert.That(Server.System<MobCommandSystem>().Command(hand, MobCommand.Attack(outside)), Is.True);
            });

            await RunTicks(60);
            await Server.WaitAssertion(() =>
            {
                Assert.That(SEntMan.HasComponent<ActiveNPCComponent>(hand), Is.True, "Precondition: his senses run.");
                Assert.That(HasTarget(), Is.True, "the target of an attack command was dropped");
                Server.System<MobCommandSystem>().Clear(hand);
            });

            await RunTicks(60);
            await Server.WaitAssertion(() => Assert.That(HasTarget(), Is.False, "numob kept a target the crew won't fight"));
        });
    }

    /// <summary>Runs the body with NPCs awake though no player is near them.</summary>
    private async Task StayAwake(Func<Task> body)
    {
        var cfg = Server.ResolveDependency<IConfigurationManager>();
        await Server.WaitPost(() => cfg.SetCVar(CCVars.NPCPauseWhenNoPlayersInRange, false));
        try
        {
            await body();
        }
        finally
        {
            await Server.WaitPost(() => cfg.SetCVar(CCVars.NPCPauseWhenNoPlayersInRange, true));
        }
    }

    /// <summary>Crew stop fighting one who has given up, as numob's combat does.</summary>
    [Test]
    public async Task CrewLeaveOneWhoGaveUp()
    {
        var home = await CreateDeck(new Vector2(240, 0), 5, gravity: true);
        var near = await CreateDeck(new Vector2(240, 7), 5, gravity: true);
        await Server.WaitAssertion(() =>
        {
            SEntMan.EnsureComponent<WGCrewOnSightComponent>(home);
            var hand = ConvoyCrew(home, "WGCrewDeckhand", "reavers", new Vector2(1.5f, 4.5f));
            var enemy = SEntMan.SpawnAtPosition(Hostile, new EntityCoordinates(near, new Vector2(1.5f, 0.5f)));
            var weapons = Server.System<WGCrewWeaponSystem>();
            Assert.That(weapons.CanEngage(hand, enemy), Is.True, "Precondition: an on-sight hand fires on an enemy he sees.");

            SEntMan.EnsureComponent<MobMoraleComponent>(enemy).State = MobMoraleState.Surrender;
            Assert.That(weapons.CanEngage(hand, enemy), Is.False, "the crewman still fights one who surrendered");
        });
    }

    /// <summary>
    /// A crewman's carried ammo counts as his, so his gun running empty doesn't make the squad rest him while he
    /// reloads.
    /// </summary>
    [Test]
    public async Task CrewCountCarriedAmmo()
    {
        var deck = await CreateDeck(new Vector2(260, 0), 5, gravity: true);
        await Server.WaitAssertion(() =>
        {
            var hand = ConvoyCrew(deck, "WGCrewDeckhand", "reavers", new Vector2(1.5f));
            Assert.That(SEntMan.HasComponent<MobItemUseComponent>(hand), Is.True, "crew don't use items");
            Assert.That(SEntMan.HasComponent<MobInventoryComponent>(hand), Is.True, "crew have no numob inventory");
            var magazines = new EntityWhitelist { Components = new[] { "BallisticAmmoProvider" } };
            var items = Server.System<MobItemUseSystem>();
            foreach (var held in Server.System<SharedHandsSystem>().EnumerateHeld(hand).ToArray())
            {
                SEntMan.DeleteEntity(held);
            }

            var magazine = SEntMan.SpawnAtPosition("Magazine45_ACPPistolFMJ", new EntityCoordinates(deck, new Vector2(1.5f)));
            Assert.That(Server.System<SharedHandsSystem>().TryPickupAnyHand(hand, magazine), Is.True);
            Assert.That(items.Carries(hand, magazines), Is.True, "a held magazine doesn't count for a crewman");
        });
    }

    /// <summary>A zombified crewman leaves his crew and every crew role, and numob stops running him as Crew.</summary>
    [Test]
    public async Task ZombifiedCrewmanLeavesHisCrew()
    {
        var deck = await CreateDeck(new Vector2(320, -40), 5, gravity: true);
        await Server.WaitAssertion(() =>
        {
            var hand = ConvoyCrew(deck, "WGCrewDeckhand", "zombies", new Vector2(1.5f));
            SEntMan.EnsureComponent<WGCrewSecurityComponent>(hand);
            Assert.That(SEntMan.GetComponent<NumobComponent>(hand).ActiveFamily?.Id, Is.EqualTo("Crew"), "Precondition");

            Server.System<ZombieSystem>().ZombifyEntity(hand);

            Assert.That(SEntMan.HasComponent<WGCrewComponent>(hand), Is.False, "a zombie is still crew");
            Assert.That(SEntMan.HasComponent<WGCrewSecurityComponent>(hand), Is.False, "a zombie keeps a crew role");
            var numob = SEntMan.GetComponent<NumobComponent>(hand);
            Assert.That(numob.ActiveFamily?.Id, Is.Not.EqualTo("Crew"), "a zombie keeps the Crew family");
            Assert.That(SEntMan.GetComponent<HTNComponent>(hand).RootTask.Task, Is.Not.EqualTo("WGCrewCompound"),
                "a zombie runs the crew's tree");
            Assert.That(numob.Live, Is.EqualTo(numob.ActiveFamily != null), "numob counts a zombie it doesn't run");
        });
    }

    /// <summary>
    /// A hostile both a numob alert and the crewman's own security claim stays hostile when the alert's claim runs
    /// out, and goes once security lets him go too.
    /// </summary>
    [Test]
    public async Task AlertExpiryKeepsSecurityHostility()
    {
        var deck = await CreateDeck(new Vector2(340, -40), 7, gravity: true);
        await Server.WaitAssertion(() =>
        {
            var hand = Server.System<WGCrewSystem>().SpawnCrewman(WGCrewRoles.Deckhand,
                new EntityCoordinates(deck, new Vector2(1.5f, 3.5f)), "alert-owner")!.Value;
            SEntMan.GetComponent<HTNComponent>(hand).Enabled = false;
            SEntMan.EnsureComponent<WGCrewSecurityComponent>(hand).Boarding = WGCrewSecurityResponse.Hostile;
            var visitor = SEntMan.SpawnAtPosition(Hostile, new EntityCoordinates(deck, new Vector2(3.5f, 3.5f)));

            var senses = Server.System<MobSensesSystem>();
            var aggro = Server.System<MobAggroSystem>();
            var factions = Server.System<NpcFactionSystem>();
            var comp = SEntMan.GetComponent<MobSensesComponent>(hand);
            var now = Server.ResolveDependency<Robust.Shared.Timing.IGameTiming>().CurTime;
            senses.MarkHostile((hand, comp), Server.System<SharedTransformSystem>().GetMapCoordinates(visitor),
                visitor, null, now);
            Assert.That(aggro.Has(hand, visitor, MobSensesSystem.AlertAggro), Is.True, "Precondition: the alert gave aggro.");

            var security = Server.System<WGCrewSecuritySystem>();
            security.ReceiveSighting(hand, visitor);
            Assert.That(security.IsHostileVisitor(hand, visitor), Is.True, "security did not claim the alert's hostile");

            aggro.Release(hand, visitor, MobSensesSystem.AlertAggro);
            Assert.That(factions.GetHostiles(hand), Does.Contain(visitor), "the alert running out dropped security's hostility");

            security.Reset(hand);
            Assert.That(factions.GetHostiles(hand), Does.Not.Contain(visitor), "the hostility outlived every claim");
        });
    }

    /// <summary>A crewman's misses are numob's MobAim, with the miss chances of his skill.</summary>
    [Test]
    public async Task CrewMissByMobAimAtTheirSkill()
    {
        var deck = await CreateDeck(new Vector2(360, -40), 5, gravity: true);
        await Server.WaitAssertion(() =>
        {
            var hand = ConvoyCrew(deck, "WGCrewDeckhand", "aim", new Vector2(1.5f));
            var senses = SEntMan.GetComponent<MobSensesComponent>(hand);
            var stranger = SEntMan.SpawnAtPosition(Hostile, new Robust.Shared.Map.EntityCoordinates(deck, new Vector2(3.5f)));
            Server.System<MobSensesSystem>().Report(hand, stranger, keepUntil: STiming.CurTime + TimeSpan.FromSeconds(60));
            SEntMan.GetComponent<WGCrewComponent>(hand).Skill = WGCrewSkill.Green;
            Server.System<NumobSystem>().ReapplyTraits(hand);
            var aim = SEntMan.GetComponent<MobAimComponent>(hand);
            var green = SkillTrait<MobAimComponent>(WGCrewSkill.Green);
            Assert.That(aim.MissStart, Is.EqualTo(green.MissStart));
            Assert.That(aim.MissEnd, Is.EqualTo(green.MissEnd));
            Assert.That(SEntMan.GetComponent<NumobComponent>(hand).ActiveTraits, Does.Contain(WGCrewSkills.Of(WGCrewSkill.Green).Trait));
            Assert.That(SEntMan.GetComponent<MobSensesComponent>(hand), Is.SameAs(senses), "A new skill retunes his senses in place.");
            Assert.That(Server.System<MobSensesSystem>().GetKnown(hand, stranger), Is.Not.Null, "and he still knows of the stranger.");
        });
    }
}
