#nullable enable
using System.Collections.Generic;
using Content.Server._WG.Numob;
using Content.Server.NPC.HTN;
using Content.Server.NPC.Systems;
using Content.Shared._WG.CCVar;
using Content.Shared.NPC.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.Numob;

/// <summary>
/// Families and who a mob fights: conversion is on by default, a family's relations override factions, module rules
/// drop or hold hostiles, and a faction change that only the catch-all family would take keeps the mob's family.
/// </summary>
[TestFixture]
[TestOf(typeof(MobFamilySystem))]
public sealed class NumobFamilyTest
{
    // A hive xeno: the Xenos family, which converts, on XenoCompound, a convert root.
    private const string Converted = "MobXeno";

    // A carp: the Dragon faction makes it Wildlife, a family matched by faction alone.
    private const string Wildlife = "MobCarp";

    private const string Kin = "WGTestNumobKin";
    private const string Foe = "WGTestNumobFoe";
    private const string Friend = "WGTestNumobFriend";
    private const string Neighbour = "WGTestNumobNeighbour";

    // Catch-alls below AnyAnimal, so no mob ever picks them; the tests pin them on the mob's Numob.
    [TestPrototypes]
    private const string Prototypes = @"
- type: mobFamily
  id: WGTestNumobKin
  desc: Test family whose relations name the three below.
  priority: -1000
  hostileTo: [ WGTestNumobFoe ]
  alliedWith: [ WGTestNumobFriend ]
  spares: [ WGTestNumobNeighbour ]

- type: mobFamily
  id: WGTestNumobFoe
  desc: Test family the kin fight on sight.
  priority: -1001

- type: mobFamily
  id: WGTestNumobFriend
  desc: Test family the kin count as allies.
  priority: -1002

- type: mobFamily
  id: WGTestNumobNeighbour
  desc: Test family the kin leave be until hurt.
  priority: -1003
";

    /// <summary>With default cvars a mob of a converting family is taken onto numob as it spawns; the kill switch stops it.</summary>
    [Test]
    public async Task ConvertIsOnByDefaultTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var cfg = server.ResolveDependency<IConfigurationManager>();
        var map = await pair.CreateTestMap();
        EntityUid converted = default, left = default;

        await server.WaitAssertion(() =>
        {
            Assert.That(NumobCVars.NumobConvert.DefaultValue, Is.True, "conversion is off by default");
            Assert.That(cfg.GetCVar(NumobCVars.NumobConvert), Is.True, "Precondition: the test server keeps the default.");
            var prototype = server.ProtoMan.Index<EntityPrototype>(Converted);
            Assert.That(prototype.Components.ContainsKey(entMan.ComponentFactory.GetComponentName(typeof(NumobComponent))),
                Is.False, "Precondition: the prototype does not carry Numob itself.");
            converted = entMan.SpawnAttachedTo(Converted, map.GridCoords);
        });

        await server.WaitRunTicks(1);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.TryGetComponent<NumobComponent>(converted, out var ai), Is.True, "the spawned mob was not converted");
            Assert.Multiple(() =>
            {
                Assert.That(ai!.ActiveFamily?.Id, Is.EqualTo("Xenos"));
                Assert.That(ai.ActiveRoot, Is.Not.Null, "the converted mob has no numob root");
                Assert.That(ai.Live, Is.True);
                Assert.That(entMan.GetComponent<HTNComponent>(converted).RootTask.Task, Is.EqualTo(ai.ActiveRoot?.Id),
                    "the converted mob kept its stock root");
            });
        });

        try
        {
            await server.WaitPost(() =>
            {
                cfg.SetCVar(NumobCVars.NumobConvert, false);
                left = entMan.SpawnAttachedTo(Converted, map.GridCoords);
            });
            await server.WaitRunTicks(1);
            await server.WaitAssertion(() =>
            {
                Assert.That(entMan.HasComponent<NumobComponent>(left), Is.False, "the kill switch did not stop conversion");
            });
        }
        finally
        {
            await server.WaitPost(() => cfg.SetCVar(NumobCVars.NumobConvert, true));
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>Report 2483: darkness doesn't hide anyone from a rogue silicon.</summary>
    [Test]
    public async Task RogueSiliconsSeeInTheDarkTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid silicon = default;

        await server.WaitPost(() => silicon = entMan.SpawnAttachedTo("MobRogueSiliconScrapFlayer", map.GridCoords));
        await server.WaitRunTicks(1);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<NumobComponent>(silicon).ActiveFamily?.Id, Is.EqualTo("Silicons"));
            var senses = entMan.GetComponent<MobSensesComponent>(silicon);
            Assert.That(senses.DarkSightRange, Is.EqualTo(100f));
            Assert.That(senses.DarkFactor, Is.EqualTo(1f));
            entMan.DeleteEntity(silicon);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>An allied family is ignored and spared one is ignored until it hurts the mob, both against factions, and hostileTo adds hostiles.</summary>
    [Test]
    public async Task FamilyRelationsDecideHostilesTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var timing = server.ResolveDependency<IGameTiming>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            NumobTestKit.Floor(pair, map, 8, 6);
            var families = entMan.System<MobFamilySystem>();
            var sensesSystem = entMan.System<MobSensesSystem>();
            var ai = entMan.System<NumobSystem>();

            // The foe shares the mob's faction; the friend and the neighbour are of a faction it is hostile to.
            var mob = Pinned(entMan, Kin, NumobTestKit.Tile(map, 2, 2), "Syndicate");
            var foe = Pinned(entMan, Foe, NumobTestKit.Tile(map, 3, 2), "Syndicate");
            var friend = Pinned(entMan, Friend, NumobTestKit.Tile(map, 2, 4), "NanoTrasen");
            var neighbour = Pinned(entMan, Neighbour, NumobTestKit.Tile(map, 4, 4), "NanoTrasen");

            Assert.Multiple(() =>
            {
                Assert.That(families.Relation(mob, foe), Is.EqualTo(MobFamilyRelation.Hostile));
                Assert.That(families.Relation(mob, friend), Is.EqualTo(MobFamilyRelation.Allied));
                Assert.That(families.Relation(mob, neighbour), Is.EqualTo(MobFamilyRelation.Spared));
                Assert.That(families.Relation(foe, mob), Is.EqualTo(MobFamilyRelation.None), "a relation went both ways");
                Assert.That(entMan.System<NpcFactionSystem>().IsEntityFriendly(mob, foe), Is.True, "Precondition: the foe's faction is friendly.");
                Assert.That(ai.IsAlly(mob, foe), Is.False, "a family the mob is hostile to counts as an ally by faction");
                Assert.That(ai.IsAlly(mob, friend), Is.True, "an allied family is no ally against its faction");
                Assert.That(ai.IsAlly(mob, neighbour), Is.False, "a spared family counts as an ally");
            });

            // Braced, so the foe in sight is noticed in one pass; the others are told of as known hostiles too.
            var senses = entMan.EnsureComponent<MobSensesComponent>(mob);
            sensesSystem.Brace(senses, timing.CurTime + TimeSpan.FromHours(1));
            sensesSystem.Report(mob, friend);
            sensesSystem.Report(mob, neighbour);
            sensesSystem.Refresh(mob, senses);

            Assert.Multiple(() =>
            {
                Assert.That(Knows(senses, foe), Is.True, "a hostileTo family in sight was not taken as a hostile");
                Assert.That(Knows(senses, friend), Is.False, "an allied family was kept as a hostile");
                Assert.That(Knows(senses, neighbour), Is.False, "a spared family that never hurt the mob was kept as a hostile");
            });

            sensesSystem.RecordThreat((mob, senses), neighbour);
            sensesSystem.Refresh(mob, senses);
            Assert.Multiple(() =>
            {
                Assert.That(Knows(senses, neighbour), Is.True, "a spared family that hurt the mob was let be");
                Assert.That(Knows(senses, friend), Is.False);
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A rule of Ignore drops a hostile from the mob's known ones, and Hold keeps it known, held and never picked.</summary>
    [Test]
    public async Task RulesIgnoreAndHoldHostilesTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var probe = server.System<NumobRulesProbeSystem>();

        try
        {
            await server.WaitAssertion(() =>
            {
                NumobTestKit.Floor(pair, map, 10, 7);
                var sensesSystem = entMan.System<MobSensesSystem>();
                var mob = NumobTestKit.Mob(entMan, NumobTestKit.Merc, NumobTestKit.Tile(map, 2, 3));
                entMan.EnsureComponent<MobRulesComponent>(mob);
                var ignored = entMan.SpawnAttachedTo("MobHuman", NumobTestKit.Tile(map, 6, 1));
                var held = entMan.SpawnAttachedTo("MobHuman", NumobTestKit.Tile(map, 6, 3));
                var engaged = entMan.SpawnAttachedTo("MobHuman", NumobTestKit.Tile(map, 6, 5));
                probe.Verdicts[(mob, ignored)] = MobVerdict.Ignore;
                probe.Verdicts[(mob, held)] = MobVerdict.Hold;

                foreach (var hostile in new[] { ignored, held, engaged })
                {
                    sensesSystem.Report(mob, hostile);
                }

                var senses = entMan.GetComponent<MobSensesComponent>(mob);
                sensesSystem.Refresh(mob, senses);

                Assert.Multiple(() =>
                {
                    Assert.That(Knows(senses, ignored), Is.False, "an ignored hostile stayed known");
                    Assert.That(senses.Known.Find(k => k.Uid == held)?.Held, Is.True, "a held hostile is not known as held");
                    Assert.That(senses.Known.Find(k => k.Uid == engaged)?.Held, Is.False, "a hostile with no rule is held");
                    Assert.That(senses.Hostile, Is.EqualTo(engaged), "the mob did not pick the one hostile it may fight");
                });
            });
        }
        finally
        {
            probe.Verdicts.Clear();
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>A faction change only the catch-all would take keeps the mob's family; one a real family takes moves it.</summary>
    [Test]
    public async Task FactionChangeToCatchAllKeepsFamilyTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid mob = default;
        NumobComponent ai = default!;

        await server.WaitAssertion(() =>
        {
            mob = NumobTestKit.Mob(entMan, Wildlife, map.GridCoords);
            ai = entMan.GetComponent<NumobComponent>(mob);
            Assert.That(ai.ActiveFamily?.Id, Is.EqualTo("Wildlife"), "Precondition: the carp is wildlife.");

            var factions = entMan.System<NpcFactionSystem>();
            factions.ClearFactions(mob);
            // Passive matches AnyPrey, so leave the carp factionless to exercise the catch-all.
            Assert.That(entMan.System<MobFamilySystem>().Find(mob)?.ID, Is.EqualTo("AnyAnimal"),
                "Precondition: only the catch-all takes the factionless carp.");
        });

        // The family system picks again at its next update.
        await server.WaitRunTicks(2);
        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(ai.ActiveFamily?.Id, Is.EqualTo("Wildlife"), "the catch-all took the mob from its family");
                Assert.That(ai.Live, Is.True);
            });

            var factions = entMan.System<NpcFactionSystem>();
            factions.ClearFactions(mob);
            factions.AddFaction(mob, "Xeno");
        });

        await server.WaitRunTicks(2);
        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(ai.ActiveFamily?.Id, Is.EqualTo("Stalkers"), "a faction a real family takes did not move the mob");
                Assert.That(entMan.GetComponent<HTNComponent>(mob).RootTask.Task, Is.EqualTo(ai.ActiveRoot?.Id));
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Spawns a mercenary pinned to a family, asleep with its planning off, in only the given faction.</summary>
    private static EntityUid Pinned(IEntityManager entMan, string family, EntityCoordinates at, string faction)
    {
        var mob = entMan.SpawnAttachedTo(NumobTestKit.Merc, at);
        var ai = entMan.ComponentFactory.GetComponent<NumobComponent>();
        ai.Family = family;
        entMan.AddComponent(mob, ai);
        Assert.That(ai.ActiveFamily?.Id, Is.EqualTo(family), $"Precondition: the mob runs the pinned family {family}.");
        if (entMan.TryGetComponent<HTNComponent>(mob, out var htn))
        {
            htn.Enabled = false;
            entMan.System<NPCSystem>().SleepNPC(mob, htn);
        }

        var factions = entMan.System<NpcFactionSystem>();
        factions.ClearFactions(mob);
        factions.AddFaction(mob, faction);
        return mob;
    }

    /// <summary>Whether the mob's senses know the hostile.</summary>
    private static bool Knows(MobSensesComponent senses, EntityUid hostile)
    {
        return senses.Known.Exists(k => k.Uid == hostile);
    }

    /// <summary>Specialists and leaders take precedence over their ordinary factions and the generic boss exclusion.</summary>
    [Test]
    public async Task SpecialistFamiliesAndEquipment()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var mobs = new Dictionary<EntityUid, string>();
        await server.WaitAssertion(() =>
        {
            NumobTestKit.Floor(pair, map, 12, 8);
            void Spawn(string prototype, string family, int x)
            {
                mobs.Add(em.SpawnAttachedTo(prototype, NumobTestKit.Tile(map, x, 3)), family);
            }

            Spawn("MobMercenarySpecialistMedic", "MercenaryMedics", 1);
            Spawn("MobSyndicateNavalMedicA", "SyndicateMedics", 3);
            Spawn("MobMercenaryCaptain", "MercenaryBosses", 5);
            Spawn("MobExplorerBoss", "ExplorerBosses", 7);
            Spawn("MobPunkGangerPistol", "Punks", 9);
        });

        await server.WaitRunTicks(3);
        await server.WaitAssertion(() =>
        {
            foreach (var (uid, expected) in mobs)
            {
                Assert.That(em.GetComponent<NumobComponent>(uid).ActiveFamily?.Id, Is.EqualTo(expected));
                Assert.That(em.HasComponent<MobRoutineComponent>(uid), Is.True, expected);
                if (expected is "MercenaryMedics" or "SyndicateMedics")
                {
                    Assert.That(em.GetComponent<MobAidComponent>(uid).Medic, Is.True, expected);
                    Assert.That(em.System<MobItemUseSystem>().Carries(uid,
                        new Content.Shared.Whitelist.EntityWhitelist { Components = new[] { "Defibrillator" } }),
                        Is.True, expected);
                }
                else if (expected == "Punks")
                {
                    var loot = em.GetComponent<MobLootComponent>(uid);
                    Assert.That(loot.Bodies && loot.Floor && loot.Storage, Is.True);
                    Assert.That(loot.Wants, Is.Not.Empty);
                    Assert.That(em.GetComponent<MobWaryComponent>(uid).Warns, Is.True);
                }
                else
                    Assert.That(em.HasComponent<MobLeaderComponent>(uid), Is.True, expected);
            }
        });
        await pair.CleanReturnAsync();
    }
}

/// <summary>Gives the verdicts a test sets to numob's rules pass, as a module with its own rules of engagement would.</summary>
public sealed class NumobRulesProbeSystem : EntitySystem
{
    /// <summary>The verdict for each mob and hostile pair.</summary>
    public readonly Dictionary<(EntityUid Mob, EntityUid Target), MobVerdict> Verdicts = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<MobJudgeHostileEvent>(OnJudge);
    }

    private void OnJudge(ref MobJudgeHostileEvent args)
    {
        if (Verdicts.TryGetValue((args.Mob, args.Target), out var verdict))
            args.Rule(verdict);
    }
}
