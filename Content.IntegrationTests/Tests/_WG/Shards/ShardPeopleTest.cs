#nullable enable
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Content.IntegrationTests.Pair;
using Content.Server._NF.CryoSleep;
using Content.Server._WG.Shards;
using Content.Server.Body.Systems;
using Content.Server.Database;
using Content.Server.GameTicking;
using Content.Shared._Mono;
using Content.Shared._WG.Shards;
using Content.Shared._WG.Synthetics;
using Content.Shared.Actions;
using Content.Shared.Alert;
using Content.Shared.Body.Systems;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Prototypes;
using Content.Shared.CCVar;
using Content.Shared.CombatMode.Pacification;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared._Shitmed.Targeting;
using Content.Shared.Humanoid;
using Content.Shared.Inventory;
using Content.Shared.Mech.Components;
using Content.Shared.Mech.EntitySystems;
using Content.Shared.Mech.Equipment.Components;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Preferences;
using Content.Shared.Speech.Components;
using Content.Shared.Sprite;
using Content.Shared.Storage.EntitySystems;
using Robust.Server.GameObjects;
using Robust.Server.Player;
using Robust.Shared;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Log;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Manager;
using Robust.Shared.Serialization.Manager.Attributes;
using Robust.UnitTesting;

namespace Content.IntegrationTests.Tests._WG.Shards;

/// <summary>What is in it can't be written to a file.</summary>
[RegisterComponent]
public sealed partial class ShardUnwritableComponent : Component
{
    [DataField]
    public List<AlertKey> Keys = new();
}

/// <summary>
/// People and animals go to disk with their zone and come back as they were, and a player who left gets back into their
/// body.
/// </summary>
[TestFixture]
public sealed class ShardPeopleTest
{
    private const string Kind = "WGShardAsclepiu";

    private static readonly (string Slot, string Item)[] Clothes =
    {
        ("jumpsuit", "ClothingUniformJumpsuitColorGrey"),
        ("back", "ClothingBackpack"),
        ("gloves", "ClothingHandsGlovesColorYellow"),
    };

    private static readonly string[] Packed = { "Wrench", "Crowbar", "FoodBreadPlain", "SheetSteel10" };

    private static async Task<TestPair> Pair(bool connected = false)
    {
        var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true, Connected = connected, DummyTicker = true });
        await pair.Server.WaitPost(() =>
        {
            var cfg = pair.Server.CfgMan;
            cfg.SetCVar(CVars.GameAutoPauseEmpty, false);
            cfg.SetCVar(WGShardCVars.PracticeTrips, 0);
            cfg.SetCVar(WGShardCVars.HalfSize, 24);
            cfg.SetCVar(WGShardCVars.EmptySeconds, 100000f);
            cfg.SetCVar(WGShardCVars.BlinkMinutes, 0f);
            ShardLoadTest.NoLimits(cfg);
            cfg.SetCVar(WGShardCVars.Enabled, true);
        });
        return pair;
    }

    private static async Task Return(TestPair pair)
    {
        var shards = pair.Server.System<WGShardSystem>();
        await pair.Server.WaitPost(() =>
        {
            foreach (var shard in shards.Shards.ToList())
            {
                shards.Delete(shard);
            }
        });
        await Until(pair, () => shards.Shards.Count == 0, "the zones are deleted");

        // The next test clears the server thing by thing, and a body doesn't take that well.
        await pair.Server.WaitPost(() =>
        {
            var bodies = new List<EntityUid>();
            var query = pair.Server.EntMan.AllEntityQueryEnumerator<HumanoidAppearanceComponent>();
            while (query.MoveNext(out var body, out _))
            {
                bodies.Add(body);
            }

            bodies.ForEach(body => pair.Server.EntMan.DeleteEntity(body));
        });
        await pair.CleanReturnAsync();
    }

    private static async Task Until(TestPair pair, Func<bool> done, string what)
    {
        for (var i = 0; i < 6000; i++)
        {
            if (done())
                return;

            await pair.RunTicksSync(3);
        }

        Assert.Fail($"Waited too long until {what}.");
    }

    private static async Task Until(TestPair pair, WGShard shard, WGShardState state)
    {
        await Until(pair, () => shard.State == state && !shard.Busy || shard.Fault != null, $"the zone is {state}");
        Assert.That(shard.Fault, Is.Null);
    }

    private static async Task<WGShard> Zone(TestPair pair, int seed)
    {
        WGShard shard = default!;
        await pair.Server.WaitPost(() => shard = pair.Server.System<WGShardSystem>().Create(Kind, seed));
        await Until(pair, shard, WGShardState.Awake);
        return shard;
    }

    private static async Task Do(TestPair pair, WGShard shard, Func<WGShardSystem, WGShard, bool> what, WGShardState then)
    {
        await pair.Server.WaitAssertion(() => Assert.That(what(pair.Server.System<WGShardSystem>(), shard), Is.True));
        await Until(pair, shard, then);
    }

    private static Task Store(TestPair pair, WGShard shard) => Do(pair, shard, (shards, zone) => shards.Store(zone), WGShardState.Stored);

    private static Task Blink(TestPair pair, WGShard shard) => Do(pair, shard, (shards, zone) => shards.Blink(zone), WGShardState.Awake);

    private static Task Wake(TestPair pair, WGShard shard)
    {
        return Do(pair, shard, (shards, zone) =>
        {
            shards.Wake(zone);
            return true;
        }, WGShardState.Awake);
    }

    /// <summary>The server dies and starts again.</summary>
    private static async Task<Dictionary<Guid, WGShard>> Kill(TestPair pair)
    {
        var shards = pair.Server.System<WGShardSystem>();
        await pair.Server.WaitPost(shards.Killed);
        await Until(pair, () => shards.Listed, "the list is read");
        return shards.Shards.ToDictionary(shard => shard.Id);
    }

    private static EntityUid Spawn(TestPair pair, WGShard shard, string proto, float x, float y)
    {
        return pair.Server.EntMan.SpawnAttachedTo(proto, new EntityCoordinates(shard.Map!.Value, x + 0.5f, y + 0.5f));
    }

    private static void Animal(TestPair pair, WGShard shard, string type, float x, float y)
    {
        pair.Server.System<MetaDataSystem>().SetEntityName(Spawn(pair, shard, type, x, y), $"Our {type}");
    }

    /// <summary>A person of a species, not of standard size, dressed, laden, hurt, short of blood, drugged and hungry.</summary>
    private static EntityUid Person(TestPair pair, WGShard shard, string species, float x, float y, float width, float height)
    {
        var server = pair.Server;
        var ents = server.EntMan;
        var types = server.ResolveDependency<IPrototypeManager>();
        var body = Spawn(pair, shard, types.Index<Content.Shared.Humanoid.Prototypes.SpeciesPrototype>(species).Prototype, x, y);
        var profile = HumanoidCharacterProfile.RandomWithSpecies(species).WithName($"One of the {species}").WithAge(41);
        profile = profile.WithCharacterAppearance(profile.Appearance.WithWidth(width).WithHeight(height));
        server.System<SharedHumanoidAppearanceSystem>().LoadProfile(body, profile);
        server.System<MetaDataSystem>().SetEntityName(body, $"{profile.Name}, {width} by {height}");

        foreach (var (slot, item) in Clothes)
        {
            var worn = Spawn(pair, shard, item, x, y);
            var dressed = server.System<InventorySystem>().TryEquip(body, worn, slot, silent: true, force: true);
            Assert.That(dressed || species != "Human", Is.True, $"a human can wear {item}");
            if (!dressed || slot != "back")
                continue;

            foreach (var packed in Packed)
            {
                Assert.That(server.System<SharedStorageSystem>().Insert(worn, Spawn(pair, shard, packed, x, y), out _, playSound: false), Is.True, $"{packed} fits into the backpack");
            }
        }

        server.System<SharedHandsSystem>().TryPickupAnyHand(body, Spawn(pair, shard, "Screwdriver", x, y));
        var harm = server.System<DamageableSystem>();

        // Not just anywhere: an arm that is hurt lets go of what it holds.
        harm.TryChangeDamage(body, new DamageSpecifier(types.Index<DamageTypePrototype>("Blunt"), 17), true, targetPart: TargetBodyPart.Torso);
        harm.TryChangeDamage(body, new DamageSpecifier(types.Index<DamageTypePrototype>("Heat"), 9), true, targetPart: TargetBodyPart.Torso);
        var blood = server.System<BloodstreamSystem>();
        blood.TryModifyBloodLevel(body, -20);
        blood.TryAddToChemicals(body, new Solution("Water", 7));
        if (ents.TryGetComponent(body, out HungerComponent? hunger))
            server.System<HungerSystem>().SetHunger(body, 61, hunger);
        return body;
    }

    /// <summary>Some heal by and by, and the air of a planet doesn't agree with everybody.</summary>
    private static string About(double harm) => $"about {Math.Round(harm / 4) * 4}";

    private static string Round(double number) => number.ToString("0.0", CultureInfo.InvariantCulture);

    /// <summary>What a body is like, down to what is in its pockets. What moves on by itself is rounded or left out.</summary>
    private static Dictionary<string, string> Look(RobustIntegrationTest.ServerIntegrationInstance server, EntityUid body)
    {
        var ents = server.EntMan;
        var writer = server.ResolveDependency<ISerializationManager>();
        var look = new Dictionary<string, string> { ["name"] = ents.GetComponent<MetaDataComponent>(body).EntityName };
        var parts = new List<string>();
        Walk(server, body, "", parts);
        parts.Sort(StringComparer.Ordinal);
        look["parts"] = string.Join("\n", parts);

        if (ents.TryGetComponent(body, out HumanoidAppearanceComponent? humanoid))
        {
            look["looks"] = writer.WriteValue(humanoid, alwaysWrite: true, notNullableOverride: true).ToString()!.Replace("wGKept: False", "").Replace("wGKept: True", "");
            look["drawn at"] = $"{server.System<SharedScaleVisualsSystem>().GetSpriteScale(body)}";
        }

        if (ents.TryGetComponent(body, out HandsComponent? hands))
            look["hands"] = $"{string.Join(", ", hands.SortedHands)}, using {hands.ActiveHand?.Name}, holding {string.Join(", ", server.System<SharedHandsSystem>().EnumerateHeld(body, hands).Select(held => ents.GetComponent<MetaDataComponent>(held).EntityPrototype?.ID))}";
        if (ents.TryGetComponent(body, out PlayerJobComponent? job))
            look["came from"] = $"{job.SpawnCoordinates}";
        if (ents.TryGetComponent(body, out VocalComponent? voice))
            look["voice"] = $"{voice.EmoteSounds?.ID}";
        if (ents.TryGetComponent(body, out ThirstComponent? thirst))
            look["thirst"] = thirst.ActualDecayRate > 0 ? "grows" : "stands still";

        if (ents.TryGetComponent(body, out DamageableComponent? harm))
            look["hurt"] = string.Join(", ", new[] { "Blunt", "Heat" }.Select(type => $"{type} {About(harm.Damage.DamageDict.GetValueOrDefault(type).Double())}"));
        if (ents.TryGetComponent(body, out StaminaComponent? stamina))
            look["stamina"] = Round(stamina.CritThreshold);

        // Animals give milk and lay eggs, which takes a good deal at once.
        if (ents.HasComponent<HumanoidAppearanceComponent>(body) && ents.TryGetComponent(body, out HungerComponent? hunger))
            look["hunger"] = $"{Math.Round(server.System<HungerSystem>().GetHunger(hunger) / 5)}";
        if (ents.TryGetComponent(body, out FixturesComponent? fixtures))
            look["weight"] = string.Join(", ", fixtures.Fixtures.OrderBy(pair => pair.Key).Select(pair => $"{pair.Key} {Round(pair.Value.Density)} {pair.Value.Shape.Radius:0.000}"));
        look["alive"] = $"{ents.GetComponentOrNull<MobStateComponent>(body)?.CurrentState}";

        var solutions = server.System<SharedSolutionContainerSystem>();
        foreach (var name in new[] { "bloodstream", "chemicals" })
        {
            if (solutions.TryGetSolution(body, name, out _, out var solution))
                look[name] = $"{Math.Round(solution.Volume.Double() / 20)} of {solution.MaxVolume}, {string.Join(", ", solution.Contents.Select(reagent => reagent.Reagent.Prototype).Distinct().Order())}";
        }

        return look;
    }

    /// <summary>Everything in and on a body by where it is, with how many of it and how hurt. Fluids are looked at apart.</summary>
    private static void Walk(RobustIntegrationTest.ServerIntegrationInstance server, EntityUid uid, string at, List<string> parts)
    {
        var ents = server.EntMan;
        if (!ents.HasComponent<ContainerManagerComponent>(uid))
            return;

        foreach (var container in server.System<SharedContainerSystem>().GetAllContainers(uid))
        {
            var slot = container.ID;
            if (slot.StartsWith("solution@"))
                continue;

            foreach (var inside in container.ContainedEntities)
            {
                var proto = ents.GetComponent<MetaDataComponent>(inside).EntityPrototype?.ID;

                // Whoever is at the keys has it, and nobody else.
                if (proto == "CEActionToggleLookUp")
                    continue;

                var count = ents.GetComponentOrNull<Content.Shared.Stacks.StackComponent>(inside)?.Count ?? 1;
                var hurt = ents.GetComponentOrNull<DamageableComponent>(inside)?.TotalDamage.Double() ?? 0;
                parts.Add($"{at}/{slot}: {count} {proto}, hurt {About(hurt)}");
                Walk(server, inside, $"{at}/{slot}", parts);
            }
        }
    }

    /// <summary>The people and animals a test put into a zone. Near a player the planet adds wild ones of its own.</summary>
    private static List<EntityUid> Bodies(TestPair pair, WGShard shard)
    {
        var ents = pair.Server.EntMan;
        var bodies = new List<EntityUid>();
        var query = ents.AllEntityQueryEnumerator<MobStateComponent, MetaDataComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var meta, out var xform))
        {
            if (xform.ParentUid == shard.Map && (ents.HasComponent<HumanoidAppearanceComponent>(uid) || meta.EntityName.StartsWith("Our ")))
                bodies.Add(uid);
        }

        return bodies;
    }

    /// <summary>
    /// Three trips, because what is worked out again on every load adds up: a large person must not weigh more and take
    /// more after each.
    /// </summary>
    [Test]
    public async Task ComeBackAsTheyWere()
    {
        await using var pair = await Pair();
        var server = pair.Server;
        var shard = await Zone(pair, 31);
        var x = -14f;
        await server.WaitPost(() =>
        {
            foreach (var (species, width, height) in new[]
                     {
                         ("Human", 1.15f, 1.15f), ("Human", 0.85f, 0.85f), ("SlimePerson", 1f, 1.1f), ("Vox", 1f, 1f), ("Diona", 1.1f, 1f), ("IPC", 1f, 0.9f), ("Thaven", 1f, 1f),
                     })
            {
                // They first came to this world somewhere else, as anybody with a job does.
                server.EntMan.AddComponent<PlayerJobComponent>(Person(pair, shard, species, x += 4, 6, width, height)).SpawnCoordinates = new System.Numerics.Vector2(x * 3, 1234);
            }

            x = -14f;
            foreach (var animal in new[] { "MobCow", "MobChicken", "MobMouse", "MobCorgi", "MobGoat" })
            {
                Animal(pair, shard, animal, x += 4, -6);
            }
        });
        await pair.RunTicksSync(30);

        Dictionary<string, Dictionary<string, string>> Everybody() => Bodies(pair, shard).Select(body => Look(server, body)).ToDictionary(look => look["name"]);
        Dictionary<string, Dictionary<string, string>> before = default!;
        await server.WaitPost(() => before = Everybody());
        Assert.That(before, Has.Count.EqualTo(12));
        Assert.That(before.Values.Count(look => look.GetValueOrDefault("hands")?.Contains("holding Screwdriver") == true), Is.GreaterThanOrEqualTo(6), "people hold what they were given");
        for (var trip = 1; trip <= 3; trip++)
        {
            await Store(pair, shard);
            Assert.That(shard.Map, Is.Null);
            await Wake(pair, shard);
            await server.WaitAssertion(() =>
            {
                var after = Everybody();
                Assert.Multiple(() =>
                {
                    Assert.That(after.Keys, Is.EquivalentTo(before.Keys));
                    foreach (var (name, was) in before)
                    {
                        foreach (var (what, value) in was)
                        {
                            Assert.That(after.GetValueOrDefault(name)?.GetValueOrDefault(what), Is.EqualTo(value), $"{what} of {name} after trip {trip}");
                        }
                    }
                });
            });
            await pair.RunTicksSync(30);
        }

        // They go on living. Animals sleep while no player is near, so they have to be woken.
        await server.WaitPost(() =>
        {
            foreach (var body in Bodies(pair, shard).Where(server.EntMan.HasComponent<Content.Server.NPC.HTN.HTNComponent>))
            {
                server.System<Content.Server.NPC.Systems.NPCSystem>().WakeNPC(body);
            }
        });
        await pair.RunTicksSync(60);
        await server.WaitAssertion(() =>
        {
            Assert.That(Bodies(pair, shard), Has.Count.EqualTo(before.Count));
            Assert.That(Bodies(pair, shard).Select(body => server.EntMan.GetComponent<MobStateComponent>(body).CurrentState), Is.All.EqualTo(MobState.Alive));
        });
        await Return(pair);
    }

    /// <summary>Somebody is packed with all they have and unpacked on a server without zones, and is as they were.</summary>
    [Test]
    public async Task AreTheSameOutOfAParcel()
    {
        await using var pair = await Pair();
        var server = pair.Server;
        var ents = server.EntMan;
        var shards = server.System<WGShardSystem>();
        var shard = await Zone(pair, 32);
        var there = await pair.CreateTestMap();
        var people = new List<EntityUid>();
        await server.WaitPost(() =>
        {
            people.Add(Person(pair, shard, "Human", 2, 2, 1.15f, 1.15f));
            people.Add(Person(pair, shard, "Diona", 6, 2, 1f, 0.9f));
        });
        await pair.RunTicksSync(30);
        foreach (var body in people)
        {
            Dictionary<string, string> before = default!;
            System.Threading.Tasks.Task<byte[]> packing = default!;
            await server.WaitPost(() =>
            {
                before = Look(server, body);
                packing = shards.Pack(body);
                ents.DeleteEntity(body);
            });
            await Until(pair, () => packing.IsCompleted, "they are packed");
            var parcel = await packing;
            Assert.That(parcel, Has.Length.InRange(1000, 200_000));

            // Wolfgate has no zones, and nothing of this may wait for them.
            EntityUid? back = null;
            var over = false;
            await server.WaitPost(() =>
            {
                server.CfgMan.SetCVar(WGShardCVars.Enabled, false);
                shards.Unpack(parcel, "a parcel", _ => there.GridCoords, null, TimeSpan.Zero, (_, made) => (back, over) = (made, true));
            });
            await Until(pair, () => over, "they are unpacked");
            await server.WaitAssertion(() =>
            {
                Assert.That(back, Is.Not.Null);
                Assert.That(ents.GetComponent<TransformComponent>(back!.Value).MapUid, Is.EqualTo(there.MapUid));
                Assert.That(ents.GetComponent<MetaDataComponent>(back.Value).EntityPaused, Is.False);
                var after = Look(server, back.Value);
                Assert.Multiple(() =>
                {
                    foreach (var (what, value) in before)
                    {
                        Assert.That(after.GetValueOrDefault(what), Is.EqualTo(value), what);
                    }
                });
                server.CfgMan.SetCVar(WGShardCVars.Enabled, true);
            });

            // No place for them, and nothing of them is left.
            over = false;
            var end = WGUnpacked.Here;
            var bodies = 0;
            await server.WaitPost(() =>
            {
                bodies = ents.Count<HumanoidAppearanceComponent>();
                shards.Unpack(parcel, "a parcel", _ => null, null, TimeSpan.Zero, (how, made) => (end, back, over) = (how, made, true));
            });
            await Until(pair, () => over, "it is given up");
            await pair.RunTicksSync(5);
            Assert.That((end, back, ents.Count<HumanoidAppearanceComponent>()), Is.EqualTo((WGUnpacked.NoPlace, (EntityUid?) null, bodies)));

            // Until it is known whose they are, nobody can get at them. They turn out to be another server's.
            over = false;
            var whose = new System.Threading.Tasks.TaskCompletionSource<bool>();
            EntityUid? waiting = null;
            await server.WaitPost(() => shards.Unpack(parcel, "a parcel", _ => there.GridCoords, body =>
            {
                waiting = body;
                return whose.Task;
            }, TimeSpan.Zero, (how, made) => (end, back, over) = (how, made, true)));
            await Until(pair, () => waiting != null, "they are whole");
            await pair.RunTicksSync(5);
            await server.WaitAssertion(() =>
            {
                Assert.That((over, ents.GetComponent<MetaDataComponent>(waiting!.Value).EntityPaused), Is.EqualTo((false, true)));
                Assert.That(ents.GetComponent<TransformComponent>(waiting.Value).MapUid, Is.Not.EqualTo(there.MapUid));
            });
            whose.SetResult(false);
            await Until(pair, () => over, "they are elsewhere");
            await pair.RunTicksSync(5);
            Assert.That((end, back, ents.Count<HumanoidAppearanceComponent>()), Is.EqualTo((WGUnpacked.Elsewhere, (EntityUid?) null, bodies)));
        }

        await Return(pair);
    }

    /// <summary>One component that can't be written must not cost the body it is on.</summary>
    [Test]
    public async Task ABrokenComponentCostsOnlyItself()
    {
        await using var pair = await Pair();
        var server = pair.Server;
        var shard = await Zone(pair, 35);
        await server.WaitPost(() =>
        {
            var body = Person(pair, shard, "Human", 2, 2, 1f, 1f);
            server.EntMan.AddComponent<ShardUnwritableComponent>(body).Keys.Add(new AlertKey("HumanHealth", null));
        });
        await pair.RunTicksSync(5);

        // The engine and the zone both say so, and rightly.
        var failure = pair.ServerLogHandler.FailureLevel;
        pair.ServerLogHandler.FailureLevel = LogLevel.Fatal;
        await Store(pair, shard);
        pair.ServerLogHandler.FailureLevel = failure;
        await Wake(pair, shard);
        await server.WaitAssertion(() =>
        {
            var body = Bodies(pair, shard).Single();
            Assert.That(server.EntMan.HasComponent<ShardUnwritableComponent>(body), Is.False);
            Assert.That(server.System<SharedHandsSystem>().EnumerateHeld(body).Count(), Is.EqualTo(1), "the rest is all there");
        });
        await Return(pair);
    }

    /// <summary>
    /// Somebody leaves the server at home. Their zone goes to disk with them in it, the server dies, and when they are back
    /// the zone wakes and they are in their body.
    /// </summary>
    [Test]
    public async Task APlayerGetsBackIntoTheirBody()
    {
        await using var pair = await Pair(connected: true);
        var server = pair.Server;
        var ents = server.EntMan;
        var minds = server.System<SharedMindSystem>();
        var players = server.ResolveDependency<IPlayerManager>();
        var net = pair.Client.ResolveDependency<IClientNetManager>();
        var user = players.Sessions.Single().UserId;
        var login = players.Sessions.Single().Name;
        var shard = await Zone(pair, 32);
        Dictionary<string, string> before = default!;
        await server.WaitPost(() =>
        {
            var body = Person(pair, shard, "Human", 2, 2, 1.1f, 1.1f);
            minds.TransferTo(minds.GetOrCreateMind(user), body, ghostCheckOverride: true, createGhost: false);
        });
        await pair.RunTicksSync(30);
        Assert.That(server.System<WGShardSystem>().Store(shard), Is.False, "Somebody is at home.");

        await pair.Client.WaitPost(() => net.ClientDisconnect("For testing"));
        await pair.RunTicksSync(10);
        await server.WaitPost(() => before = Look(server, Bodies(pair, shard).Single()));

        // By itself, once nobody has been there for a while.
        await server.WaitPost(() => server.CfgMan.SetCVar(WGShardCVars.EmptySeconds, 1f));
        await Until(pair, shard, WGShardState.Stored);
        await server.WaitAssertion(() =>
        {
            Assert.That(server.System<WGShardSystem>().TryGetSleeper(user, out var there), Is.True);
            Assert.That(there, Is.EqualTo(shard));
            Assert.That(minds.TryGetMind(user, out _, out var mind) && mind.OwnedEntity == null, Is.True, "The mind is without a body and no ghost was made of it.");
        });

        // The next server has never heard of this player.
        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(WGShardCVars.EmptySeconds, 100000f);
            minds.WipeMind(minds.GetMind(user));
        });
        shard = (await Kill(pair))[shard.Id];
        Assert.That(shard.State, Is.EqualTo(WGShardState.Stored));

        pair.Client.SetConnectTarget(server);
        await pair.Client.WaitPost(() => net.ClientConnect(null!, 0, login));
        await Until(pair, () => shard.State == WGShardState.Awake && players.Sessions.SingleOrDefault()?.AttachedEntity is { } at && ents.GetComponent<TransformComponent>(at).MapUid == shard.Map, "the player is back in the zone");
        await server.WaitAssertion(() =>
        {
            Assert.That(players.Sessions.Single().UserId, Is.EqualTo(user));
            var after = Look(server, players.Sessions.Single().AttachedEntity!.Value);
            Assert.Multiple(() =>
            {
                foreach (var (what, value) in before)
                {
                    Assert.That(after.GetValueOrDefault(what), Is.EqualTo(value), what);
                }
            });
        });
        await pair.RunTicksSync(30);
        await Return(pair);
    }

    /// <summary>
    /// The server has just started and not read its list of zones when a player is to be spawned. They wait for their own
    /// body instead of getting another, for which the old one would be deleted.
    /// </summary>
    [Test]
    public async Task WhoeverIsEarlyWaitsForTheList()
    {
        await using var pair = await Pair(connected: true);
        var server = pair.Server;
        var shards = server.System<WGShardSystem>();
        var minds = server.System<SharedMindSystem>();
        var player = server.ResolveDependency<IPlayerManager>().Sessions.Single();
        var shard = await Zone(pair, 36);
        var spawned = false;
        await server.WaitPost(() => minds.TransferTo(minds.GetOrCreateMind(player.UserId), Person(pair, shard, "Human", 2, 2, 1f, 1f), ghostCheckOverride: true, createGhost: false));
        await Blink(pair, shard);
        await server.WaitPost(() => minds.WipeMind(minds.GetMind(player.UserId)));

        await server.WaitAssertion(() =>
        {
            shards.Killed();
            Assert.That(shards.Listed, Is.False);
            Assert.That(shards.HoldSpawn(player, () => spawned = true), Is.True, "nobody is spawned before it is known whether they have a body");
        });
        await Until(pair, () => player.AttachedEntity is { } at && shards.Shards.SingleOrDefault()?.Map is { } map && server.EntMan.GetComponent<TransformComponent>(at).MapUid == map, "the player is in their own body");
        Assert.That(Bodies(pair, shards.Shards.Single()), Has.Count.EqualTo(1));
        Assert.That(spawned, Is.False);
        await Return(pair);
    }

    /// <summary>
    /// Somebody gets another body while their own sleeps in a zone, as the crew of a scenario does, which waits for nothing.
    /// The old one is no copy of the new, so it stays with all it has.
    /// </summary>
    [Test]
    public async Task AnotherBodyCostsNobodyTheirOld()
    {
        await using var pair = await Pair(connected: true);
        var server = pair.Server;
        var shards = server.System<WGShardSystem>();
        var minds = server.System<SharedMindSystem>();
        var user = server.ResolveDependency<IPlayerManager>().Sessions.Single().UserId;
        var home = await Zone(pair, 40);
        Dictionary<string, string> before = default!;
        await server.WaitPost(() => minds.TransferTo(minds.GetOrCreateMind(user), Person(pair, home, "Human", 2, 2, 1f, 1f), ghostCheckOverride: true, createGhost: false));
        await Blink(pair, home);
        await server.WaitPost(() =>
        {
            before = Look(server, Bodies(pair, home).Single());
            minds.WipeMind(minds.GetMind(user));
        });

        var map = await pair.CreateTestMap();
        EntityUid other = default;
        await server.WaitAssertion(() =>
        {
            shards.Killed();
            Assert.That(shards.Listed, Is.False);
            other = server.EntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            minds.TransferTo(minds.GetOrCreateMind(user), other, ghostCheckOverride: true, createGhost: false);
        });
        await Until(pair, () => shards.Listed, "the list is read");
        home = shards.Shards.Single();
        await Wake(pair, home);
        await server.WaitAssertion(() =>
        {
            var old = Bodies(pair, home).Single();
            Assert.That(Look(server, old)["parts"], Is.EqualTo(before["parts"]));
            Assert.That(minds.TryGetMind(user, out _, out var mind) && mind.OwnedEntity == other, Is.True, "the player stays in the new one");
        });
        await Return(pair);
    }

    /// <summary>
    /// A round starts before the list is read. Whoever has no body in a zone is spawned as at any round start, unless they
    /// have begun to observe meanwhile.
    /// </summary>
    [TestCase(false)]
    [TestCase(true)]
    public async Task ARoundStartWaitsForTheList(bool observes)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true, DummyTicker = false, Dirty = true });
        var server = pair.Server;
        var ticker = server.System<GameTicker>();
        var shards = server.System<WGShardSystem>();
        var user = pair.Player!.UserId;
        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(CVars.GameAutoPauseEmpty, false);
            server.CfgMan.SetCVar(WGShardCVars.PracticeTrips, 0);
            server.CfgMan.SetCVar(WGShardCVars.Enabled, true);
            server.CfgMan.SetCVar(CCVars.GameDisallowLateJoins, true);
        });
        await Until(pair, () => shards.Listed, "the list is read");

        await server.WaitAssertion(() =>
        {
            shards.Killed();
            ticker.ToggleReadyAll(true);
            ticker.StartRound();
            Assert.That(shards.Listed, Is.False);
            Assert.That(ticker.UserHasJoinedGame(user), Is.False, "the spawn waits");
            if (observes)
                ticker.JoinAsObserver(pair.Player!);
        });
        await Until(pair, () => shards.Listed, "the list is read again");
        await pair.RunTicksSync(30);
        await Until(pair, () => ticker.UserHasJoinedGame(user), "the player has joined");
        await server.WaitAssertion(() => Assert.That(server.EntMan.HasComponent<HumanoidAppearanceComponent>(pair.Player!.AttachedEntity), Is.EqualTo(!observes), "in a body, though late joining is off, and an observer stays one"));
        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(WGShardCVars.Enabled, false);
            server.CfgMan.SetCVar(CCVars.GameDisallowLateJoins, false);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>A zone goes back to an older file with somebody in it who has gone to another zone since.</summary>
    [Test]
    public async Task AnOlderFileGivesABodyUp()
    {
        await using var pair = await Pair(connected: true);
        var server = pair.Server;
        var shards = server.System<WGShardSystem>();
        var minds = server.System<SharedMindSystem>();
        var user = server.ResolveDependency<IPlayerManager>().Sessions.Single().UserId;
        var one = await Zone(pair, 37);
        var other = await Zone(pair, 38);
        EntityUid body = default;
        void Go(WGShard to) => server.System<SharedTransformSystem>().SetCoordinates(body, new EntityCoordinates(to.Map!.Value, 2.5f, 2.5f));
        await server.WaitPost(() =>
        {
            body = Person(pair, one, "Human", 2, 2, 1f, 1f);
            minds.TransferTo(minds.GetOrCreateMind(user), body, ghostCheckOverride: true, createGhost: false);
        });
        await Blink(pair, one);
        var old = one.File!;
        await server.WaitPost(() => Go(other));
        await Blink(pair, other);
        await server.WaitPost(() => minds.WipeMind(minds.GetMind(user)));
        await Store(pair, one);
        await server.WaitAssertion(() =>
        {
            Assert.That(shards.TryGetSleeper(user, out var at), Is.True);
            Assert.That(at, Is.EqualTo(other));
            Assert.That(shards.Rewind(one, old), Is.True);
        });
        await Until(pair, one, WGShardState.Stored);
        Assert.That(one.File, Is.EqualTo(old));
        await server.WaitAssertion(() =>
        {
            Assert.That(shards.TryGetSleeper(user, out var at), Is.True);
            Assert.That(at, Is.EqualTo(other), "the other zone's file is still the newer one");
        });
        await Wake(pair, one);
        await server.WaitAssertion(() =>
        {
            Assert.That(Bodies(pair, one), Is.Empty, "the older file still had them");
            Assert.That(Bodies(pair, other), Has.Count.EqualTo(1));
        });
        await Return(pair);
    }

    /// <summary>
    /// Somebody goes to another server, comes back and dies, and this one crashes after each. The record of journeys says where they
    /// are, whatever is in the file of their zone.
    /// </summary>
    [Test]
    public async Task NoFileCountsForATraveller()
    {
        await using var pair = await Pair(connected: true);
        var server = pair.Server;
        var ents = server.EntMan;
        var shards = server.System<WGShardSystem>();
        var minds = server.System<SharedMindSystem>();
        var (read, write) = (shards.ReadInNoFile, shards.WriteArrivals);
        var away = new HashSet<Guid>();
        var settled = new Dictionary<Guid, WGJourneyEnd>();
        shards.ReadInNoFile = () => System.Threading.Tasks.Task.FromResult(away.ToHashSet());
        var answer = System.Threading.Tasks.Task.CompletedTask;
        shards.WriteArrivals = async journeys =>
        {
            await answer;
            lock (settled)
            {
                foreach (var (ended, how) in journeys)
                {
                    settled[ended] = how;
                }
            }
        };

        var user = server.ResolveDependency<IPlayerManager>().Sessions.Single().UserId;
        var zone = await Zone(pair, 39);
        EntityUid body = default;
        await server.WaitPost(() =>
        {
            body = Person(pair, zone, "Human", 2, 2, 1f, 1f);
            minds.TransferTo(minds.GetOrCreateMind(user), body, ghostCheckOverride: true, createGhost: false);
        });
        await Blink(pair, zone);
        var number = ents.GetComponent<WGShardSleeperComponent>(body).Body;
        Assert.That(shards.TryGetSleeper(user, out _), Is.True);

        System.Threading.Tasks.Task<byte[]> packing = default!;
        await server.WaitPost(() => packing = shards.Pack(body));
        await Until(pair, () => packing.IsCompleted, "they are packed");
        var parcel = await packing;
        async System.Threading.Tasks.Task Leave()
        {
            await server.WaitPost(() =>
            {
                away.Add(number);
                shards.Gone(user, number);
                if (minds.TryGetMind(user, out var mind, out _))
                    minds.WipeMind(mind.Value);
                ents.DeleteEntity(body);
            });
        }

        var journey = Guid.Empty;
        async System.Threading.Tasks.Task Come()
        {
            journey = Guid.NewGuid();
            EntityUid? back = null;
            var over = false;
            await server.WaitPost(() => shards.Unpack(parcel, "a parcel", _ => new EntityCoordinates(zone.Map!.Value, 2.5f, 2.5f), null, TimeSpan.Zero, (_, made) => (back, over) = (made, true)));
            await Until(pair, () => over, "they are unpacked");
            body = back!.Value;
            Assert.That(ents.GetComponent<WGShardSleeperComponent>(body).Body, Is.EqualTo(number), "the number is theirs for good");
            await server.WaitPost(() => shards.Came(body, journey));
        }

        async System.Threading.Tasks.Task Crash(int bodies, string why)
        {
            zone = (await Kill(pair))[zone.Id];
            Assert.That((shards.CountPeople(zone), shards.TryGetSleeper(user, out _)), Is.EqualTo((bodies, bodies > 0)), why);
            await Wake(pair, zone);
            await server.WaitAssertion(() => Assert.That(Bodies(pair, zone), Has.Count.EqualTo(bodies), why));
        }

        await Leave();
        Assert.That(shards.TryGetSleeper(user, out _), Is.False);
        await Crash(0, "the file is from before they left");
        await Come();
        await Crash(0, "they came, but no file had them yet");
        Assert.That(settled, Is.Empty);

        await Come();
        await Blink(pair, zone);
        await Until(pair, () => settled.Count > 0, "it is written down");
        Assert.That(settled, Is.EqualTo(new Dictionary<Guid, WGJourneyEnd> { [journey] = WGJourneyEnd.InFile }));
        away.Clear();
        await Crash(1, "the file has them now");

        await server.WaitPost(() => body = Bodies(pair, zone).Single());
        await Leave();
        settled.Clear();
        await Come();
        await server.WaitPost(() => ents.DeleteEntity(body));
        await Blink(pair, zone);
        await Until(pair, () => settled.Count > 0, "it is written down");
        Assert.That(settled, Is.EqualTo(new Dictionary<Guid, WGJourneyEnd> { [journey] = WGJourneyEnd.NoMore }), "they are no more");
        await Crash(0, "and an older file doesn't bring them back");

        // The database takes its time, and they have left, come again and been saved again before it has answered.
        settled.Clear();
        var slow = new System.Threading.Tasks.TaskCompletionSource();
        answer = slow.Task;
        await Come();
        await Blink(pair, zone);
        var first = journey;
        await Leave();
        await Come();
        await Blink(pair, zone);
        Assert.That(settled, Is.Empty);
        slow.SetResult();
        await Until(pair, () => settled.Count == 2, "both are written down");
        Assert.That(settled, Is.EqualTo(new Dictionary<Guid, WGJourneyEnd> { [first] = WGJourneyEnd.InFile, [journey] = WGJourneyEnd.InFile }));
        (shards.ReadInNoFile, shards.WriteArrivals) = (read, write);
        await Return(pair);
    }

    /// <summary>
    /// What a grid nearby keeps from fighting may fight again once they are away from it, also if they were on disk in between.
    /// Whoever is peaceful by nature stays so.
    /// </summary>
    [Test]
    public async Task PeaceEndsWithTheGridThatKeepsIt()
    {
        await using var pair = await Pair();
        var server = pair.Server;
        var ents = server.EntMan;
        var shard = await Zone(pair, 42);
        int Peaceful() => Bodies(pair, shard).Count(ents.HasComponent<PacifiedComponent>);
        await server.WaitPost(() =>
        {
            ents.AddComponent<GridPacifierComponent>(Spawn(pair, shard, "Wrench", 5, 5));
            ents.AddComponent<PacifiedComponent>(Person(pair, shard, "Human", 2, 2, 1f, 1f));
            Person(pair, shard, "Human", 4, 2, 1f, 1f);
            foreach (var body in Bodies(pair, shard))
            {
                ents.AddComponent<GridPacifiedComponent>(body).PacifiedTime = server.Timing.CurTime + TimeSpan.FromDays(1);
            }
        });
        await pair.RunTicksSync(120);
        await server.WaitAssertion(() => Assert.That(Peaceful(), Is.EqualTo(2)));
        await Store(pair, shard);
        await Wake(pair, shard);
        await server.WaitAssertion(() =>
        {
            Assert.That(Peaceful(), Is.EqualTo(2));
            var query = ents.EntityQueryEnumerator<GridPacifierComponent>();
            Assert.That(query.MoveNext(out var pacifier, out _), Is.True);
            ents.DeleteEntity(pacifier);
        });
        await pair.RunTicksSync(120);
        await server.WaitAssertion(() => Assert.That(Peaceful(), Is.EqualTo(1), "only the one who is so by nature"));
        await Return(pair);
    }

    /// <summary>
    /// A mech nobody is in knows its equipment, a broken one stays broken, and an ability keeps its one button, which is
    /// ready no sooner for the trip.
    /// </summary>
    [Test]
    public async Task MachinesAndButtonsComeBack()
    {
        await using var pair = await Pair();
        var server = pair.Server;
        var ents = server.EntMan;
        var mechs = server.System<SharedMechSystem>();
        var shard = await Zone(pair, 39);
        await server.WaitPost(() =>
        {
            var mech = Spawn(pair, shard, "MechRipley", 5, 5);
            mechs.InsertEquipment(mech, Spawn(pair, shard, "MechEquipmentGrabber", 5, 5));
            mechs.SetIntegrity(Spawn(pair, shard, "MechRipley", 9, 5), 0);
            ents.AddComponent<WGServoSurgeComponent>(Person(pair, shard, "Human", 2, 2, 1f, 1f));
        });
        await pair.RunTicksSync(5);
        var actions = server.System<SharedActionsSystem>();
        List<EntityUid> Buttons()
        {
            var buttons = new List<EntityUid>();
            var query = ents.AllEntityQueryEnumerator<MetaDataComponent>();
            while (query.MoveNext(out var uid, out var meta))
            {
                if (meta.EntityPrototype?.ID == "WGActionServoSurge")
                    buttons.Add(uid);
            }

            return buttons;
        }

        double Left() => actions.TryGetActionData(Buttons().Single(), out var action) && action.Cooldown is { } cooldown ? (cooldown.End - server.Timing.CurTime).TotalSeconds : 0;
        var left = 0d;
        await server.WaitAssertion(() =>
        {
            Assert.That(Buttons(), Has.Count.EqualTo(1));
            actions.SetCooldown(Buttons().Single(), TimeSpan.FromSeconds(1000));
            left = Left();
        });
        for (var trip = 0; trip < 2; trip++)
        {
            await Store(pair, shard);
            await Wake(pair, shard);
            await pair.RunTicksSync(5);
            await server.WaitAssertion(() =>
            {
                var query = ents.AllEntityQueryEnumerator<MechEquipmentComponent>();
                Assert.That(query.MoveNext(out var equipment), Is.True);
                Assert.That(ents.TryGetComponent(equipment!.EquipmentOwner, out MechComponent? mech), Is.True, "its equipment knows whose it is");
                Assert.That(mech!.Broken, Is.False);
                Assert.That(ents.EntityQuery<MechComponent>(true).Count(broken => broken.Broken), Is.EqualTo(1), "the broken one stays broken");
                Assert.That(Buttons(), Has.Count.EqualTo(1));
                Assert.That(Left(), Is.InRange(left - 15, left), "the time on disk doesn't count");
                left = Left();
            });
        }

        await Return(pair);
    }

    /// <summary>
    /// Somebody went from one zone to the other, and the server died with them in the files of both. They are only in the
    /// one they were seen in last, with what they carry. The same goes for a body its player has left for another since.
    /// </summary>
    /// <param name="atOnce">Whether both zones are loaded at the same time.</param>
    [TestCase(false, false)]
    [TestCase(true, false)]
    [TestCase(false, true)]
    public async Task NobodyIsInTwoZones(bool givenUp, bool atOnce)
    {
        await using var pair = await Pair(connected: true);
        var server = pair.Server;
        var minds = server.System<SharedMindSystem>();
        var players = server.ResolveDependency<IPlayerManager>();
        var net = pair.Client.ResolveDependency<IClientNetManager>();
        var user = players.Sessions.Single().UserId;
        var from = await Zone(pair, 33);
        var to = await Zone(pair, 34);
        var map = await pair.CreateTestMap();
        string[] Who(WGShard shard) => Bodies(pair, shard).Select(uid => $"{server.EntMan.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID}").Order().ToArray();
        string[] animals = default!, there = default!;
        EntityUid body = default;
        await server.WaitPost(() =>
        {
            Animal(pair, from, "MobCow", 8, 8);
            animals = Who(from);
            there = Who(to);
            body = Person(pair, from, "Human", 2, 2, 1f, 1f);
            minds.TransferTo(minds.GetOrCreateMind(user), body, ghostCheckOverride: true, createGhost: false);
        });
        await Blink(pair, to);
        var empty = to.File!;
        await Blink(pair, from);
        var older = from.File!;
        await server.WaitPost(() => server.System<SharedTransformSystem>().SetCoordinates(body, new EntityCoordinates(to.Map!.Value, 2.5f, 2.5f)));
        if (givenUp)
            await server.WaitPost(() => minds.TransferTo(minds.GetMind(user)!.Value, server.EntMan.SpawnAttachedTo("MobHuman", map.GridCoords), ghostCheckOverride: true, createGhost: false));
        await Blink(pair, to);
        await pair.Client.WaitPost(() => net.ClientDisconnect("For testing"));
        await pair.RunTicksSync(10);
        await server.WaitPost(() => minds.WipeMind(minds.GetMind(user)));

        var zones = await Kill(pair);
        await server.WaitAssertion(() =>
        {
            Assert.That(server.System<WGShardSystem>().TryGetSleeper(user, out var at), Is.EqualTo(!givenUp));
            Assert.That(at?.Id, Is.EqualTo(givenUp ? (Guid?) null : to.Id));
        });
        // The two were saved together since, so both have them only if one goes back.
        var shards = server.System<WGShardSystem>();
        await server.WaitAssertion(() => Assert.That(shards.Rewind(zones[from.Id], older), Is.True));
        await Until(pair, () => !zones[from.Id].Busy, "the older file counts");
        await server.WaitAssertion(() => Assert.That((shards.CountPeople(zones[from.Id]), shards.CountPeople(zones[to.Id])), Is.EqualTo((0, givenUp ? 0 : 1)), "an old copy is nobody"));
        if (givenUp)
        {
            // Without the file that says they gave it up, it is theirs again, and with it, it isn't.
            var last = zones[to.Id].File!;
            foreach (var (file, zone) in new[] { (empty, zones[from.Id]), (last, null) })
            {
                await server.WaitAssertion(() => Assert.That(shards.Rewind(zones[to.Id], file), Is.True));
                await Until(pair, () => !zones[to.Id].Busy, "the other file counts");
                await server.WaitAssertion(() => Assert.That(shards.TryGetSleeper(user, out var at) ? at : null, Is.EqualTo(zone)));
            }
        }

        if (atOnce)
        {
            await server.WaitPost(() =>
            {
                shards.Wake(zones[to.Id]);
                shards.Wake(zones[from.Id]);
            });
        }

        await Wake(pair, zones[from.Id]);
        await Wake(pair, zones[to.Id]);
        Assert.Multiple(() =>
        {
            Assert.That(Who(zones[from.Id]), Is.EquivalentTo(animals), "only the animals are left");
            Assert.That(Who(zones[to.Id]), Is.EquivalentTo(there.Append("MobHuman")));
        });

        // The worst moment: the older copy is there already, in a zone that isn't loaded yet.
        if (atOnce)
        {
            await server.WaitPost(() =>
            {
                server.System<SharedMapSystem>().SetPaused(map.MapUid, true);
                var found = Bodies(pair, zones[to.Id]).Single(server.EntMan.HasComponent<HumanoidAppearanceComponent>);
                server.EntMan.CopyComponent(found, server.EntMan.SpawnAttachedTo(null, map.GridCoords), server.EntMan.GetComponent<WGShardSleeperComponent>(found));
            });
            await Store(pair, zones[to.Id]);
            await Wake(pair, zones[to.Id]);
            Assert.That(Who(zones[to.Id]), Is.EquivalentTo(there.Append("MobHuman")), "the newer one stays");
        }

        await Return(pair);
    }
}