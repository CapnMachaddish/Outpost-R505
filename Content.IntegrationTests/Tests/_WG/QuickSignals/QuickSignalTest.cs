#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client._WG.QuickSignals;
using Robust.Client.ResourceManagement;
using Content.Server._WG.QuickSignals;
using Content.Server._WG.Remade.Betrayal;
using Content.Server._WG.ShipAccess;
using Content.IntegrationTests.Tests._WG.ShipAccess;
using Content.Server.Shuttles.Systems;
using Content.Server.Speech.Components;
using Content.Shared._WG.QuickSignals;
using Content.Shared._WG.RMCCore.Deafness;
using Content.Shared._WG.ShipAccess;
using Content.Shared._WG.Wolfmed.Consciousness;
using Content.Shared.Cuffs;
using Content.Shared.Bed.Sleep;
using Content.Shared.Emp;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Radio.Components;
using Content.Shared.Shuttles.Components;
using Content.Shared.Stealth.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.QuickSignals;

/// <summary>Quick signals go out over shortband to the radios that would hear it, and name the sender as radio does.</summary>
[TestFixture]
[TestOf(typeof(WGQuickSignalSystem))]
public sealed class QuickSignalTest
{
    private static readonly ProtoId<WGQuickSignalPrototype> Affirmative = "WGQuickSignalAffirmative";
    private static readonly ProtoId<WGQuickSignalPrototype> Help = "WGQuickSignalHelp";

    /// <summary>A human out on the map, wearing a headset unless told otherwise.</summary>
    private static EntityUid Crew(IEntityManager entMan, EntityCoordinates where, bool headset = true)
    {
        var mob = entMan.SpawnAttachedTo("MobHuman", where);
        if (!headset)
            return mob;

        var worn = entMan.SpawnAttachedTo("ClothingHeadsetGrey", where);
        Assert.That(entMan.System<InventorySystem>().TryEquip(mob, worn, "ears", silent: true, force: true),
            "The headset didn't go on.");
        return mob;
    }

    private static EntityUid Headset(IEntityManager entMan, EntityUid mob)
    {
        return entMan.GetComponent<WearingHeadsetComponent>(mob).Headset;
    }

    [Test]
    public async Task ReachesTheRadiosShortbandReaches()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var entMan = server.EntMan;
            var system = entMan.System<WGQuickSignalSystem>();
            EntityCoordinates At(float x) => new(map.MapUid, new Vector2(x, 0f));

            var sender = Crew(entMan, At(0f));
            var near = Crew(entMan, At(100f));
            var synthetic = entMan.SpawnAttachedTo("MobIPC", At(50f));
            var far = Crew(entMan, At(2000f));
            var bare = Crew(entMan, At(10f), headset: false);
            var dead = Crew(entMan, At(60f));
            entMan.EnsureComponent<EmpDisabledComponent>(Headset(entMan, dead));
            var deaf = Crew(entMan, At(70f));
            entMan.EnsureComponent<DeafComponent>(deaf);

            Assert.That(system.TrySend(sender, Affirmative, out var listeners), Is.EqualTo(WGQuickSignalResult.Sent));
            Assert.That(listeners, Is.EquivalentTo(new[] { near, synthetic }),
                "Only a headset or built-in radio within shortband's range, working and on someone who can hear, picks a signal up.");

            Assert.That(system.TrySend(synthetic, Affirmative, out listeners), Is.EqualTo(WGQuickSignalResult.Sent),
                "A built-in radio sends too.");
            Assert.That(listeners, Is.EquivalentTo(new[] { sender, near }));

            foreach (var uid in new[] { sender, near, synthetic, far, bare, dead, deaf })
            {
                entMan.DeleteEntity(uid);
            }
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task RefusesWhatItShould()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var entMan = server.EntMan;
            var system = entMan.System<WGQuickSignalSystem>();
            EntityCoordinates At(float x) => new(map.MapUid, new Vector2(x, 0f));

            var bare = Crew(entMan, At(0f), headset: false);
            Assert.That(system.TrySend(bare, Affirmative, out _), Is.EqualTo(WGQuickSignalResult.NoRadio));

            var eager = Crew(entMan, At(5f));
            Assert.That(system.TrySend(eager, Affirmative, out _, crewOnly: true), Is.EqualTo(WGQuickSignalResult.NoCrew));
            Assert.That(system.TrySend(eager, "WGQuickSignalNoSuchThing", out _), Is.EqualTo(WGQuickSignalResult.Unknown));
            Assert.That(system.TrySend(eager, Affirmative, out _), Is.EqualTo(WGQuickSignalResult.Sent));
            Assert.That(system.TrySend(eager, Affirmative, out _), Is.EqualTo(WGQuickSignalResult.TooSoon),
                "A second signal inside the cooldown went out.");

            var jammed = Crew(entMan, At(10f));
            var listener = Crew(entMan, At(15f));
            entMan.EnsureComponent<EmpDisabledComponent>(Headset(entMan, jammed));
            Assert.That(system.TrySend(jammed, Affirmative, out var listeners), Is.EqualTo(WGQuickSignalResult.NoSignal),
                "A radio that can't transmit sent a signal.");
            Assert.That(listeners, Is.Empty);

            var mobState = entMan.System<MobStateSystem>();
            var hands = entMan.System<SharedHandsSystem>();

            var down = Crew(entMan, At(20f));
            entMan.EnsureComponent<WolfmedDownedComponent>(down);
            Assert.That(system.TrySend(down, Affirmative, out _), Is.EqualTo(WGQuickSignalResult.Sent),
                "A downed body with a hand couldn't signal.");

            var unconscious = Crew(entMan, At(24f));
            mobState.ChangeMobState(unconscious, MobState.Critical);
            Assert.That(system.TrySend(unconscious, Affirmative, out _), Is.EqualTo(WGQuickSignalResult.Incapacitated),
                "An unconscious body signalled.");

            var maimed = Crew(entMan, At(21f));
            hands.RemoveHands(maimed);
            entMan.EnsureComponent<WolfmedDownedComponent>(maimed);
            Assert.That(system.TrySend(maimed, Affirmative, out _), Is.EqualTo(WGQuickSignalResult.NoHands),
                "A downed body with no hand signalled.");

            var handless = Crew(entMan, At(22f));
            hands.RemoveHands(handless);
            Assert.That(system.TrySend(handless, Affirmative, out _), Is.EqualTo(WGQuickSignalResult.Sent),
                "Only the downed need a hand: a body on its feet without one was refused.");

            var corpse = Crew(entMan, At(23f));
            mobState.ChangeMobState(corpse, MobState.Dead);
            Assert.That(system.TrySend(corpse, Affirmative, out _), Is.EqualTo(WGQuickSignalResult.Incapacitated));

            var bound = Crew(entMan, At(30f));
            var cuffs = entMan.SpawnAttachedTo("Handcuffs", At(30f));
            Assert.That(entMan.System<SharedCuffableSystem>().TryAddNewCuffs(bound, bound, cuffs), "The cuffs didn't go on.");
            Assert.That(system.TrySend(bound, Affirmative, out _), Is.EqualTo(WGQuickSignalResult.Cuffed));
            entMan.EnsureComponent<WolfmedDownedComponent>(bound);
            Assert.That(system.TrySend(bound, Affirmative, out _), Is.EqualTo(WGQuickSignalResult.Cuffed),
                "Cuffs stopped holding once their wearer went down.");

            var asleep = Crew(entMan, At(25f));
            Assert.That(entMan.System<SleepingSystem>().TrySleeping(asleep), "The sleeper stayed awake.");
            Assert.That(system.TrySend(asleep, Affirmative, out _), Is.EqualTo(WGQuickSignalResult.Incapacitated));

            foreach (var uid in new[] { bare, eager, jammed, listener, down, unconscious, maimed, handless, corpse, bound, asleep })
            {
                entMan.DeleteEntity(uid);
            }
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The notice carries the radio name, a ship only when neither it nor the sender hides, and a place only when asked.</summary>
    [Test]
    public async Task NamesTheSenderAsRadioDoes()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var entMan = server.EntMan;
            var system = entMan.System<WGQuickSignalSystem>();
            var prototypes = server.ResolveDependency<IPrototypeManager>();
            var plain = prototypes.Index(Affirmative);
            var locating = prototypes.Index(Help);
            entMan.System<MetaDataSystem>().SetEntityName(map.Grid, "Kestrel");

            var sender = Crew(entMan, map.GridCoords);
            var name = entMan.GetComponent<MetaDataComponent>(sender).EntityName;

            var radio = Headset(entMan, sender);
            var notice = system.Describe(sender, radio, plain);
            Assert.Multiple(() =>
            {
                Assert.That(notice.Sender, Is.EqualTo(name));
                Assert.That(notice.Ship, Is.EqualTo("Kestrel"));
                Assert.That(notice.Located, Is.False, "An ordinary signal gave the sender's position away.");
                Assert.That(notice.Position, Is.EqualTo(Vector2.Zero));
            });

            var source = notice.Source;
            notice = system.Describe(sender, radio, locating);
            Assert.That(notice.Source, Is.EqualTo(source));
            Assert.That(notice.Located, Is.True);
            Assert.That(notice.Position, Is.EqualTo(entMan.System<SharedTransformSystem>().GetWorldPosition(sender)));

            entMan.EnsureComponent<VoiceOverrideComponent>(sender).NameOverride = "Nobody";
            notice = system.Describe(sender, radio, plain);
            Assert.That(notice.Source, Is.Not.EqualTo(source), "A disguise can be matched to who is under it.");
            Assert.That(notice.Sender, Is.EqualTo("Nobody"), "A disguised voice signalled under the real name.");
            Assert.That(notice.Ship, Is.Null, "A disguised voice still named its ship.");

            entMan.RemoveComponent<VoiceOverrideComponent>(sender);
            entMan.System<ShuttleSystem>().AddIFFFlag(map.Grid, IFFFlags.HideLabel);
            Assert.That(system.Describe(sender, radio, plain).Ship, Is.Null, "A ship hiding its label was named.");

            // Who is told whose head to put the icon over: the sender always, others nearby, and no one else while cloaked.
            var near = Crew(entMan, map.GridCoords);
            var far = Crew(entMan, new EntityCoordinates(map.MapUid, new Vector2(WGQuickSignalSystem.HeadRange + 10f, 0f)));
            Assert.Multiple(() =>
            {
                Assert.That(system.ShowsHead(near, sender, own: false), Is.True);
                Assert.That(system.ShowsHead(far, sender, own: false), Is.False, "A recipient out of sight was told whose body it was.");
            });
            entMan.EnsureComponent<StealthComponent>(sender);
            Assert.Multiple(() =>
            {
                Assert.That(system.ShowsHead(near, sender, own: false), Is.False, "A cloaked sender was given away.");
                Assert.That(system.ShowsHead(sender, sender, own: true), Is.True, "A cloaked sender lost their own icon.");
            });
            entMan.RemoveComponent<StealthComponent>(sender);
            entMan.DeleteEntity(near);
            entMan.DeleteEntity(far);

            // A radio with a name of its own, as a lure headset has, gives that one.
            entMan.EnsureComponent<WGLureComponent>(radio).Name = "Alice";
            Assert.That(system.Describe(sender, radio, plain).Sender, Is.EqualTo("Alice"));

            entMan.DeleteEntity(sender);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>In a crowd a signal goes to the nearest strangers, an urgent one to more of them, and always to crew.</summary>
    [Test]
    public async Task ACrowdTakesTheNearestAndTheCrew()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var entMan = server.EntMan;
            var system = entMan.System<WGQuickSignalSystem>();
            var hands = entMan.System<SharedHandsSystem>();
            var access = entMan.System<WGShipAccessServerSystem>();
            var prototypes = server.ResolveDependency<IPrototypeManager>();
            var plain = prototypes.Index(Affirmative);
            var urgent = prototypes.Index(Help);
            Assert.That(urgent.Urgent && !plain.Urgent);

            var (sender, _) = ShipAccessTest.SpawnPersonWithCard(entMan, hands, map, "Sender", 1);
            var (mate, _) = ShipAccessTest.SpawnPersonWithCard(entMan, hands, map, "Mate", 2);
            entMan.System<SharedTransformSystem>().SetCoordinates(mate, new EntityCoordinates(map.MapUid, new Vector2(500f, 0f)));
            var ship = new Entity<WGShipAccessComponent>(map.Grid.Owner, entMan.EnsureComponent<WGShipAccessComponent>(map.Grid.Owner));
            Assert.That(access.TryAddPerson(ship, sender) && access.TryAddPerson(ship, mate));

            var strangers = new List<EntityUid>();
            for (var i = 1; i <= 4; i++)
            {
                strangers.Add(entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(map.MapUid, new Vector2(i * 20f, 0f))));
            }

            // Farthest first, so the order they were heard in can't be what picks them.
            var heard = strangers.Append(mate).Reverse().ToList();
            var reach = server.CfgMan.GetCVar(WGQuickSignalCVars.Reach);
            var urgentReach = server.CfgMan.GetCVar(WGQuickSignalCVars.UrgentReach);
            try
            {
                server.CfgMan.SetCVar(WGQuickSignalCVars.Reach, 2);
                server.CfgMan.SetCVar(WGQuickSignalCVars.UrgentReach, 3);

                Assert.That(system.Reached(sender, plain, heard),
                    Is.EqualTo(strangers.Take(2).Select(uid => (uid, false)).Append((mate, true))));
                Assert.That(system.Reached(sender, urgent, heard),
                    Is.EqualTo(strangers.Take(3).Select(uid => (uid, false)).Append((mate, true))));

                Assert.That(system.Reached(sender, plain, heard, crewOnly: true), Is.EqualTo(new[] { (mate, true) }));
                Assert.That(system.InCrew(sender) && !system.InCrew(strangers[0]));

                server.CfgMan.SetCVar(WGQuickSignalCVars.Reach, 0);
                Assert.That(system.Reached(sender, plain, heard), Has.Count.EqualTo(5), "0 should be no limit.");
            }
            finally
            {
                server.CfgMan.SetCVar(WGQuickSignalCVars.Reach, reach);
                server.CfgMan.SetCVar(WGQuickSignalCVars.UrgentReach, urgentReach);
            }

            foreach (var uid in strangers.Append(mate).Append(sender))
            {
                entMan.DeleteEntity(uid);
            }
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>On a busy channel routine signals fold into one notice; urgent ones and the crew's don't.</summary>
    [Test]
    public async Task ABusyChannelFoldsRoutineSignals()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;

        await client.WaitAssertion(() =>
        {
            var system = client.System<WGQuickSignalClientSystem>();
            system.Clear();
            client.CfgMan.SetCVar(WGQuickSignalCVars.Sound, false);

            try
            {
                var source = 0;
                WGQuickSignalEvent From(ProtoId<WGQuickSignalPrototype> signal) =>
                    new() { Signal = signal, Sender = "Tester", Source = ++source };

                for (var i = 0; i < WGQuickSignalClientSystem.BusyAfter; i++)
                {
                    system.Receive(From(Affirmative));
                }

                Assert.That(system.Chips, Has.Count.EqualTo(3));
                Assert.That(system.Folded, Is.Zero);

                system.Receive(From(Affirmative));
                system.Receive(From(Affirmative));
                Assert.That(system.Chips, Has.Count.EqualTo(3), "A routine signal got its own notice on a busy channel.");
                Assert.That(system.Folded, Is.EqualTo(2));

                system.Receive(From(Help));
                Assert.That(system.Chips[^1].Signal, Is.EqualTo(Help.Id), "An urgent signal was folded away.");

                var crew = From(Affirmative);
                crew.Crew = true;
                system.Receive(crew);
                Assert.That(system.Chips[^1].Source, Is.EqualTo(crew.Source), "A crewmate's signal was folded away.");
                Assert.That(system.Folded, Is.EqualTo(2));
            }
            finally
            {
                system.Clear();
                client.CfgMan.SetCVar(WGQuickSignalCVars.Sound, true);
            }
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task EverySignalHasItsStrings()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;

        await server.WaitAssertion(() =>
        {
            var loc = server.ResolveDependency<ILocalizationManager>();
            var signals = server.ResolveDependency<IPrototypeManager>().EnumeratePrototypes<WGQuickSignalPrototype>().ToList();
            Assert.That(signals, Has.Count.GreaterThanOrEqualTo(5));
            Assert.Multiple(() =>
            {
                foreach (var signal in signals)
                {
                    Assert.That(loc.HasString(signal.Name), $"{signal.ID} has no name string.");
                    Assert.That(loc.HasString(signal.Label), $"{signal.ID} has no wheel label string.");
                }

                Assert.That(signals.Select(s => s.Order).Distinct().Count(), Is.EqualTo(signals.Count),
                    "Two signals share a place on the wheel.");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Each signal's glyph is a file or an RSI state the client has.</summary>
    [Test]
    public async Task EverySignalHasItsIcon()
    {
        await using var pair = await PoolManager.GetServerClient();
        var client = pair.Client;

        await client.WaitAssertion(() =>
        {
            var cache = client.ResolveDependency<IResourceCache>();
            Assert.Multiple(() =>
            {
                foreach (var signal in client.ResolveDependency<IPrototypeManager>().EnumeratePrototypes<WGQuickSignalPrototype>())
                {
                    switch (signal.Icon)
                    {
                        case SpriteSpecifier.Texture texture:
                            Assert.That(cache.ContentFileExists(texture.TexturePath), $"{signal.ID}: {texture.TexturePath} is missing.");
                            break;
                        case SpriteSpecifier.Rsi rsi:
                            Assert.That(cache.GetResource<RSIResource>(rsi.RsiPath).RSI.TryGetState(rsi.RsiState, out _),
                                $"{signal.ID}: {rsi.RsiPath} has no state {rsi.RsiState}.");
                            break;
                        default:
                            Assert.Fail($"{signal.ID} has no icon.");
                            break;
                    }
                }
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A repeated signal counts up on its notice instead of stacking, and the player's own doesn't locate them.</summary>
    [Test]
    public async Task NoticesStackAndRepeat()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;

        await client.WaitAssertion(() =>
        {
            var system = client.System<WGQuickSignalClientSystem>();
            var prototypes = client.ResolveDependency<IPrototypeManager>();
            system.Clear();
            client.CfgMan.SetCVar(WGQuickSignalCVars.Sound, false);

            try
            {
                var warning = new WGQuickSignalEvent { Signal = "WGQuickSignalWarning", Sender = "Tester" };
                system.Show(warning, prototypes.Index(warning.Signal));
                system.Show(warning, prototypes.Index(warning.Signal));
                Assert.That(system.Chips, Has.Count.EqualTo(1));
                Assert.That(system.Chips[0].Count, Is.EqualTo(2));

                // The same signal for the crew alone is labelled so, and needs a notice of its own.
                var forCrew = new WGQuickSignalEvent { Signal = warning.Signal, Sender = "Tester", CrewOnly = true };
                system.Show(forCrew, prototypes.Index(forCrew.Signal));
                Assert.That(system.Chips, Has.Count.EqualTo(2), "A crew-only signal was counted on an open one's notice.");
                system.Clear();
                system.Show(warning, prototypes.Index(warning.Signal));

                var help = new WGQuickSignalEvent { Signal = Help, Sender = "Tester", Located = true, Position = new Vector2(10f, 0f) };
                Assert.That(system.Marks, Is.Empty, "A signal that doesn't locate went on the radar.");
                system.Show(help, prototypes.Index(Help));
                Assert.That(system.Chips, Has.Count.EqualTo(2));
                Assert.That(system.Chips[1].Located, Is.True);

                // The radar draws these marks, and they exist only on the client that was sent the signal.
                Assert.That(system.Marks, Has.Count.EqualTo(1));
                Assert.That(system.Marks[0].Position, Is.EqualTo(new Vector2(10f, 0f)));
                Assert.That(system.Marks[0].Label, Does.Contain("Tester"));
                help.Position = new Vector2(20f, 0f);
                system.Show(help, prototypes.Index(Help));
                Assert.That(system.Marks, Has.Count.EqualTo(1), "A repeated signal left its old mark behind.");
                Assert.That(system.Marks[0].Position, Is.EqualTo(new Vector2(20f, 0f)));

                // Someone else under the same name is not the same sender.
                system.Show(new WGQuickSignalEvent { Signal = Help, Sender = "Tester", Source = 2, Located = true }, prototypes.Index(Help));
                Assert.That(system.Marks, Has.Count.EqualTo(2), "A namesake's signal replaced the first sender's mark.");
                Assert.That(system.Chips, Has.Count.EqualTo(3), "A namesake's signal was counted on the first sender's notice.");

                system.Receive(new WGQuickSignalEvent { Signal = Help, Sender = "Me", Source = 3, Own = true, Located = true });
                Assert.That(system.Marks, Has.Count.EqualTo(2), "The player's own signal went on their radar.");

                Assert.That(system.Chips[^1].Source, Is.EqualTo(3), "The player's own signal put no notice up.");
                Assert.That(system.Chips[^1].Located, Is.False, "The player was pointed to themself.");

                // The icon pops up over a sender the player was told about, and only that one.
                var body = client.EntMan.Spawn(null, MapCoordinates.Nullspace);
                system.Receive(new WGQuickSignalEvent { Signal = Affirmative, Sender = "Near", Source = 30, Body = client.EntMan.GetNetEntity(body) });
                system.Receive(new WGQuickSignalEvent { Signal = Affirmative, Sender = "Far", Source = 31 });
                Assert.That(system.Heads.Keys, Is.EquivalentTo(new[] { body }));
                client.EntMan.DeleteEntity(body);

                for (var i = 0; i < 6; i++)
                {
                    system.Show(new WGQuickSignalEvent { Signal = Affirmative, Sender = $"Crew {i}", Source = 10 + i }, prototypes.Index(Affirmative));
                }

                Assert.That(system.Chips, Has.Count.EqualTo(4), "Notices pile up past the cap.");
            }
            finally
            {
                system.Clear();
                client.CfgMan.SetCVar(WGQuickSignalCVars.Sound, true);
            }
        });

        await pair.CleanReturnAsync();
    }
}
