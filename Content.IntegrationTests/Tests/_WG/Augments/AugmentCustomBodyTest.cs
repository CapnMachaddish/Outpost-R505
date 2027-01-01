#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Content.Client._WG.Augments.UI;
using Content.IntegrationTests.Pair;
using Content.Server._Goobstation.PairedExtendable;
using Content.Server._WG.Augments;
using Content.Server._WG.BodyRig;
using Content.Server.Database;
using Content.Server.Preferences.Managers;
using Content.Server.Station.Systems;
using Content.Shared._Mono.Traits.Physical;
using Content.Shared._Shitmed.Body.Events;
using Content.Shared._WG.Augments;
using Content.Shared._WG.BodyRig;
using Content.Shared.Body.Components;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Humanoid;
using Content.Shared.Preferences;
using Content.Shared.Prying.Components;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using ClientBodyRigSystem = Content.Client._WG.BodyRig.BodyRigSystem;

namespace Content.IntegrationTests.Tests._WG.Augments;

/// <summary>
/// A custom body takes augments limb by limb: each goes in the limb it was picked for and in no other, works with that
/// limb's hand, is counted and lost by itself, and one for a limb the body lacks is kept. The creator shows the body's
/// own limbs.
/// </summary>
[TestFixture]
[TestOf(typeof(WGAugmentSystem))]
public sealed class AugmentCustomBodyTest
{
    private const string Arm = "WGAugmentCyberLeftArm";
    private const string Tool = "WGAugmentLeftToolArm";
    private const string Hand = "WGAugmentDexLeftHand";
    private const string Style = "WGAugmentStyleCyborg";

    [TestPrototypes]
    private const string Prototypes = @"
- type: wgAugment
  id: WGTestCustomMissingLeftArm
  name: wg-augment-cyber-arm
  description: wg-augment-cyber-arm-desc
  slot: LeftArm
  kind: Missing
";

    private static readonly WGAugmentPlace Second = new(WGAugmentSlot.LeftArm, 1);
    private static readonly WGAugmentPlace SecondHand = new(WGAugmentSlot.LeftHand, 1);

    /// <summary>The human template with a second pair of arms and hands.</summary>
    private static async Task<(string Hash, BodyRigData Rig)> FourArms(TestPair pair, string name = "Lower")
    {
        BodyRigData rig = default!;
        await pair.Client.WaitPost(() =>
        {
            rig = pair.Client.System<ClientBodyRigSystem>().Template("Human", Sex.Male)!.Clone();
            foreach (var side in new[] { BodyRigSide.Left, BodyRigSide.Right })
            {
                var arm = rig.Parts.First(p => p.Kind == BodyRigKind.Arm && p.Side == side).Clone();
                arm.Name = $"{name} {side} arm";
                rig.Parts.Add(arm);
                var hand = rig.Parts.First(p => p.Kind == BodyRigKind.Hand && p.Side == side).Clone();
                hand.Parent = rig.Parts.Count - 1;
                rig.Parts.Add(hand);
            }
        });
        Assert.That(BodyRigRules.Validate(rig.Clone(), BodyRigRules.Limits.Default), Is.Null);
        return (BodyRigSystem.Hash(rig), rig);
    }

    private static HumanoidCharacterProfile Character(string? hash)
    {
        return HumanoidCharacterProfile.DefaultWithSpecies("Human").WithBodyRig(hash);
    }

    private static async Task<(string Hash, BodyRigData Rig)> Stored(TestPair pair, string name = "Lower")
    {
        var (hash, rig) = await FourArms(pair, name);
        var db = pair.Server.ResolveDependency<IServerDbManager>();
        Assert.That((await db.SaveBodyRigAsync(Guid.NewGuid(), 0, "Four arms", hash, BodyRigCodec.Encode(rig, false), 8)).Error, Is.Null);
        return (hash, rig);
    }

    private static async Task<EntityUid> Spawn(TestPair pair, EntityCoordinates at, HumanoidCharacterProfile profile)
    {
        var server = pair.Server;
        EntityUid mob = default;
        await server.WaitPost(() => mob = server.System<StationSpawningSystem>().SpawnPlayerMob(at, job: null, profile, station: null));
        await PoolManager.WaitUntil(server, () => server.EntMan.HasComponent<BodyRigLimbsComponent>(mob), maxTicks: 300);
        return mob;
    }

    /// <summary>Each augment goes in its own limb, whether the body is there when it spawns or has to be fetched.</summary>
    [Test]
    public async Task EachLimbIsItsOwn()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var entities = server.EntMan;
        var augments = server.System<WGAugmentSystem>();
        var bodies = server.System<SharedBodySystem>();
        var rigs = server.System<BodyRigSystem>();
        var extendables = server.System<PairedExtendableSystem>();
        var map = await pair.CreateTestMap();
        var (hash, rig) = await Stored(pair);
        var none = new Dictionary<WGAugmentPlace, WGAugmentChoice>();

        var profile = Character(hash)
            .WithAugments(new Dictionary<WGAugmentPlace, WGAugmentChoice> { [Second] = new(Arm, Style), [SecondHand] = new(Hand, Style) })
            .WithAugmentImplants(new WGAugmentPick[] { new(Tool, 1) });
        Assert.That(profile.AugmentImplants.Select(i => i.Index), Is.EqualTo(new byte[] { 1 }));

        for (var i = 0; i < 2; i++)
        {
            var mob = await Spawn(pair, map.GridCoords, profile);
            await server.WaitAssertion(() =>
            {
                var limbs = entities.GetComponent<BodyRigLimbsComponent>(mob);
                var hands = entities.GetComponent<HandsComponent>(mob);
                Assert.Multiple(() =>
                {
                    Assert.That(bodies.GetBodyChildrenOfType(mob, BodyPartType.Arm).Count(), Is.EqualTo(4));
                    Assert.That(bodies.GetBodyChildrenOfType(mob, BodyPartType.Hand).Count(), Is.EqualTo(4));
                    Assert.That(hands.Count, Is.EqualTo(4));
                    Assert.That(limbs.Parts, Has.Count.EqualTo(rig.Parts.Count), "A limb stands for no part of the body, or for two.");
                    Assert.That(augments.Unfitted(mob, profile), Is.Empty);
                    Assert.That(augments.ReadBody(mob, none, none).Keys, Is.EquivalentTo(new[] { Second, SecondHand }),
                        "Cyberware is in a limb it wasn't picked for.");
                    Assert.That(augments.ReadImplants(mob), Is.EquivalentTo(new WGAugmentPick[] { new(Tool, 1) }));
                });

                // What folds out of an arm comes to the hand on it.
                var used = new HashSet<string>();
                for (var n = 0; n < 2; n++)
                {
                    var arm = rigs.LimbAt((mob, limbs), BodyPartType.Arm, BodyPartSymmetry.Left, n);
                    Assert.That(arm, Is.Not.Null);
                    Assert.That(extendables.ToggleExtendable(mob, "Crowbar", HandLocation.Left, out var item, part: arm));
                    var held = hands.Hands.Values.Single(hand => hand.HeldEntity == item);
                    Assert.That(held.Name, Is.EqualTo(rigs.HandOf(mob, arm!.Value)));
                    Assert.That(used.Add(held.Name));
                }

                entities.DeleteEntity(mob);
            });
        }

        // A cybernetic arm comes with its own hand, which is not an augment by itself.
        var plain = await Spawn(pair, map.GridCoords, Character(hash)
            .WithAugments(new Dictionary<WGAugmentPlace, WGAugmentChoice> { [Second] = new("WGAugmentJawsOfLifeLeftArm", Style) }));
        await server.WaitAssertion(() =>
        {
            Assert.That(augments.ReadBody(plain, none, none).Keys, Is.EquivalentTo(new[] { Second }));
            Assert.That(entities.GetComponent<HandsComponent>(plain).Count, Is.EqualTo(4));
            var limbs = entities.GetComponent<BodyRigLimbsComponent>(plain);
            Assert.That(limbs.Parts, Has.Count.EqualTo(rig.Parts.Count));

            // A limb replaced in someone's hands leaves what they hold there, and nothing else behind.
            var slots = entities.EntityQuery<BodyPartComponent>().Where(p => p.Body == plain).Sum(p => p.Children.Count);
            var names = entities.GetComponent<HandsComponent>(plain).Hands.Keys.ToList();
            var hand = entities.GetComponent<HandsComponent>(plain).Hands[rigs.HandOf(plain, rigs.LimbAt((plain, limbs), BodyPartType.Arm, BodyPartSymmetry.Left, 0)!.Value)!];
            var held = entities.SpawnAttachedTo("Crowbar", map.GridCoords);
            Assert.That(server.System<SharedHandsSystem>().TryPickup(plain, held, hand.Name));
            Assert.That(rigs.ReplaceLimb((plain, limbs), rigs.LimbAt((plain, limbs), BodyPartType.Arm, BodyPartSymmetry.Left, 0)!.Value, "WGAugmentLeftArm"), Is.Not.Null);
            Assert.That(rigs.ReplaceLimb((plain, limbs), rigs.LimbAt((plain, limbs), BodyPartType.Hand, BodyPartSymmetry.Left, 0)!.Value, "DexLeftHand"), Is.Not.Null);
            Assert.That(hand.HeldEntity, Is.EqualTo(held), "Replacing the arm or the hand dropped what it held.");
            Assert.That(entities.GetComponent<HandsComponent>(plain).Hands.Keys, Is.EquivalentTo(names));
            Assert.That(entities.EntityQuery<BodyPartComponent>().Where(p => p.Body == plain).Sum(p => p.Children.Count), Is.EqualTo(slots));
            entities.DeleteEntity(plain);
        });

        // An implant that needs a cybernetic arm doesn't go in a natural one.
        var flesh = Character(hash).WithAugmentImplants(new WGAugmentPick[] { new(Tool, 1) });
        var natural = await Spawn(pair, map.GridCoords, flesh);
        await server.WaitAssertion(() =>
        {
            Assert.That(augments.Unfitted(natural, flesh), Is.EquivalentTo(new WGAugmentPick[] { new(Tool, 1) }));
            entities.DeleteEntity(natural);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>An arm a character starts without has a place it can be put in.</summary>
    [Test]
    public async Task MissingArmsCanBePutOn()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var entities = server.EntMan;
        var rigs = server.System<BodyRigSystem>();
        var map = await pair.CreateTestMap();
        var (hash, _) = await Stored(pair);
        var profile = Character(hash).WithAugments(new Dictionary<WGAugmentPlace, WGAugmentChoice>
        {
            [Second] = new("WGTestCustomMissingLeftArm", null),
        });

        // With the body there when it spawns, and fetched.
        for (var i = 0; i < 2; i++)
        {
            var mob = await Spawn(pair, map.GridCoords, profile);
            await server.WaitAssertion(() =>
            {
                var limbs = entities.GetComponent<BodyRigLimbsComponent>(mob);
                Assert.That(rigs.LimbAt((mob, limbs), BodyPartType.Arm, BodyPartSymmetry.Left, 0), Is.Not.Null);
                Assert.That(rigs.LimbAt((mob, limbs), BodyPartType.Arm, BodyPartSymmetry.Left, 1), Is.Null);
                var torso = entities.GetComponent<BodyComponent>(mob).RootContainer.ContainedEntity!.Value;
                var open = entities.GetComponent<BodyRigSocketsComponent>(torso).Open;
                Assert.That(open.Select(s => (s.Type, s.Side)), Is.EqualTo(new[] { (BodyPartType.Arm, BodyPartSymmetry.Left) }));
                Assert.That(entities.GetComponent<HandsComponent>(mob).Count, Is.EqualTo(3));
                entities.DeleteEntity(mob);
            });
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A trait's arms take the place of the first on each side, whether the body is there when the trait is added or
    /// has to be fetched, and the augments on them go in after.
    /// </summary>
    [Test]
    public async Task TraitArmsAreTheFirst()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var entities = server.EntMan;
        var augments = server.System<WGAugmentSystem>();
        var rigs = server.System<BodyRigSystem>();
        var map = await pair.CreateTestMap();
        // Its own body, as a server used by another test before has that one's at hand.
        var (hash, rig) = await Stored(pair, "Trait");
        var profile = Character(hash)
            .WithTraitPreference("PrybarProsthetics", server.ProtoMan)
            .WithAugments(new Dictionary<WGAugmentPlace, WGAugmentChoice> { [WGAugmentSlot.LeftHand] = new(Hand, Style) });

        foreach (var fetched in new[] { true, false })
        {
            EntityUid mob = default;
            await server.WaitPost(() =>
            {
                mob = server.System<StationSpawningSystem>().SpawnPlayerMob(map.GridCoords, job: null, profile, station: null);
                Assert.That(rigs.IsFitted(mob), Is.Not.EqualTo(fetched));
                entities.AddComponent<PrybarProstheticsComponent>(mob);
                augments.ReapplyOverTraits(mob, profile);
            });
            await PoolManager.WaitUntil(server, () => rigs.IsFitted(mob), maxTicks: 300);
            await server.WaitAssertion(() =>
            {
                var limbs = entities.GetComponent<BodyRigLimbsComponent>(mob);
                string? At(BodyPartType type, BodyPartSymmetry side, int n) => rigs.LimbAt((mob, limbs), type, side, n) is { } limb
                    ? entities.GetComponent<MetaDataComponent>(limb).EntityPrototype?.ID
                    : null;
                Assert.Multiple(() =>
                {
                    Assert.That(At(BodyPartType.Arm, BodyPartSymmetry.Left, 0), Is.EqualTo("JawsOfLifeLeftArm"));
                    Assert.That(At(BodyPartType.Arm, BodyPartSymmetry.Right, 0), Is.EqualTo("JawsOfLifeRightArm"));
                    Assert.That(At(BodyPartType.Arm, BodyPartSymmetry.Left, 1), Is.EqualTo("LeftArmHuman"));
                    Assert.That(At(BodyPartType.Arm, BodyPartSymmetry.Right, 1), Is.EqualTo("RightArmHuman"));
                    Assert.That(At(BodyPartType.Hand, BodyPartSymmetry.Left, 0), Is.EqualTo("DexLeftHand"), "The augment didn't go on the trait's arm.");
                    Assert.That(entities.GetComponent<HandsComponent>(mob).Count, Is.EqualTo(4));
                    Assert.That(limbs.Parts, Has.Count.EqualTo(rig.Parts.Count));
                    Assert.That(entities.HasComponent<PryingComponent>(mob), Is.True);
                });
                entities.DeleteEntity(mob);
            });
        }

        // A body that turns out not to exist leaves the species' arms, which the trait's replace.
        EntityUid plain = default;
        await server.WaitPost(() =>
        {
            plain = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            entities.GetComponent<HumanoidAppearanceComponent>(plain).BodyRig = new string('0', hash.Length);
            rigs.FitStored(plain, null);
            entities.AddComponent<PrybarProstheticsComponent>(plain);
        });
        await server.WaitAssertion(() =>
        {
            Assert.That(augments.ReadInstalled(plain), Does.Contain((ProtoId<WGAugmentPrototype>) "WGAugmentJawsOfLifeLeftArm"));
            Assert.That(entities.GetComponent<HandsComponent>(plain).Count, Is.EqualTo(2));
            entities.DeleteEntity(plain);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Two bought hands are marked one by one once they are in. One stolen is lost by itself, and one for an arm the
    /// body lacks is kept with its unlock.
    /// </summary>
    [Test]
    public async Task CopiesAreLostOneByOne()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var entities = server.EntMan;
        var augments = server.System<WGAugmentSystem>();
        var rigs = server.System<BodyRigSystem>();
        var prefs = server.ResolveDependency<IServerPreferencesManager>();
        var map = await pair.CreateTestMap();
        var (hash, _) = await Stored(pair);
        var user = pair.Player!.UserId;
        var slot = 0;
        await server.WaitPost(() => slot = prefs.GetPreferences(user).SelectedCharacterIndex);

        HumanoidCharacterProfile Saved() => (HumanoidCharacterProfile) prefs.GetPreferences(user).Characters[slot];

        async Task Run(Func<Task?> save)
        {
            Task? task = null;
            await server.WaitPost(() => task = save());
            if (task == null)
                return;
            await PoolManager.WaitUntil(server, () => task.IsCompleted, maxTicks: 300);
            Assert.That(task.IsCompletedSuccessfully, $"The save failed: {task.Exception}");
        }

        var third = new WGAugmentPlace(WGAugmentSlot.LeftHand, 2);
        var picked = new Dictionary<WGAugmentPlace, WGAugmentChoice>
        {
            [WGAugmentSlot.LeftHand] = new(Hand, Style),
            [SecondHand] = new(Hand, Style),
            [third] = new(Hand, Style),
        };
        var profile = Character(hash).WithAugments(picked).WithAugmentUnlocks(new ProtoId<WGAugmentPrototype>[] { Hand, Hand, Hand });
        await Run(() => prefs.SetProfile(user, slot, profile));

        var mob = await Spawn(pair, map.GridCoords, profile);
        await server.WaitPost(() => augments.OnSpawned(mob, user, profile, new WGAugmentSpawnSlot(slot, EntityUid.Invalid)));
        var unfitted = new HashSet<WGAugmentPick>();
        EntityUid first = default;
        await server.WaitAssertion(() =>
        {
            unfitted = augments.Unfitted(mob, profile);
            Assert.That(unfitted, Is.EquivalentTo(new WGAugmentPick[] { new(Hand, 2) }));

            var limbs = entities.GetComponent<BodyRigLimbsComponent>(mob);
            for (byte n = 0; n < 2; n++)
            {
                var hand = rigs.LimbAt((mob, limbs), BodyPartType.Hand, BodyPartSymmetry.Left, n)!.Value;
                Assert.That(entities.TryGetComponent(hand, out WGAugmentPaidComponent? paid), $"Hand {n} isn't marked as paid for.");
                Assert.That(paid!.Augments[Hand], Is.EqualTo(new WGAugmentMark(new WGAugmentOwner(user, slot), mob, n)));
                if (n == 0)
                    first = hand;
            }
        });
        var played = new WGAugmentSystem.PlayedCharacter(slot, EntityUid.Invalid, mob, new(picked), new()) { Unfitted = unfitted };

        // With all of them where they were, nothing changes.
        await Run(() => augments.SaveBody(user, played, mob));
        await server.WaitAssertion(() =>
        {
            Assert.That(Saved().Augments.Keys, Is.EquivalentTo(picked.Keys));
            Assert.That(Saved().AugmentUnlocks, Has.Count.EqualTo(3));
        });

        // The first hand is cut off and sold.
        await Run(() =>
        {
            var ev = new AmputateAttemptEvent(first);
            entities.EventBus.RaiseLocalEvent(first, ref ev);
            Assert.That(entities.GetComponent<BodyPartComponent>(first).Body, Is.Null, "The hand wasn't cut off.");
            var lost = augments.LoseDestroyed((first, entities.GetComponent<WGAugmentPaidComponent>(first)));
            entities.DeleteEntity(first);
            return lost;
        });
        await server.WaitAssertion(() =>
        {
            Assert.That(Saved().Augments.Keys, Is.EquivalentTo(new[] { SecondHand, third }), "The wrong copy was taken.");
            Assert.That(Saved().AugmentUnlocks, Has.Count.EqualTo(2));
        });

        await Run(() => augments.SaveBody(user, played, mob));
        await server.WaitAssertion(() =>
        {
            Assert.That(Saved().Augments.Keys, Is.EquivalentTo(new[] { SecondHand, third }));
            Assert.That(Saved().AugmentUnlocks, Has.Count.EqualTo(2));
            entities.DeleteEntity(mob);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Places, picks and copies keep their number in the database and in an exported character.</summary>
    [Test]
    public async Task NumbersAreKept()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        await server.WaitAssertion(() =>
        {
            var choices = new Dictionary<WGAugmentPlace, WGAugmentChoice>
            {
                [WGAugmentSlot.LeftArm] = new(Arm, Style),
                [Second] = new(Arm, Style),
            };
            var implants = new HashSet<WGAugmentPick> { Tool, new(Tool, 1) };
            var stored = WGAugmentRules.ToStored(choices, implants);
            Assert.Multiple(() =>
            {
                Assert.That(stored, Does.Contain("LeftArm#2:" + Arm));
                Assert.That(WGAugmentRules.FromStored(stored), Is.EquivalentTo(choices));
                Assert.That(WGAugmentRules.ImplantsFromStored(stored), Is.EquivalentTo(implants));
                Assert.That(WGAugmentPlace.TryParse("LeftArm#1", out _), Is.False);
                Assert.That(WGAugmentPlace.TryParse("LeftArm#300", out _), Is.False);
                Assert.That(WGAugmentPlace.TryParse("7", out _), Is.True, "Stored by number before slots had names.");
            });

            var copies = new ProtoId<WGAugmentPrototype>[] { Hand, Hand, Tool };
            var found = new ProtoId<WGAugmentPrototype>[] { Hand };
            var unlocks = WGAugmentRules.ToStored(copies, found);
            Assert.That(WGAugmentRules.UnlocksFromStored(unlocks), Is.EquivalentTo(copies));
            Assert.That(WGAugmentRules.FoundFromStored(unlocks), Is.EquivalentTo(found));

            var appearance = server.System<SharedHumanoidAppearanceSystem>();
            var profile = Character(null).WithAugments(choices).WithAugmentImplants(implants).WithAugmentUnlocks(copies).WithAugmentFound(found);
            var node = appearance.ToDataNode(profile);
            using var stream = new System.IO.MemoryStream(System.Text.Encoding.UTF8.GetBytes(node.ToString()!));
            var read = appearance.FromStream(stream, pair.Player!);
            Assert.That(read.Augments, Is.EquivalentTo(choices));
            Assert.That(read.AugmentImplants, Is.EquivalentTo(implants));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Each hand after the second leaves the torso room for one implant less. What has no room is kept, unfitted.</summary>
    [Test]
    public async Task SpareHandsTakeImplantRoom()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var augments = server.System<WGAugmentSystem>();
        var map = await pair.CreateTestMap();
        var (hash, rig) = await Stored(pair);
        var implants = new WGAugmentPick[] { "WGAugmentMuscleFibers", "WGAugmentDermalArmor" };
        var plating = new Dictionary<WGAugmentPlace, WGAugmentChoice> { [WGAugmentSlot.Chest] = new("WGAugmentCyberChest", Style) };
        var profile = Character(hash).WithAugmentImplants(implants);
        Assert.That(WGAugmentLayout.SpareHands(rig), Is.EqualTo(2));

        // The body is read for the first to spawn, and is there for the rest, as it is for any player.
        var first = await Spawn(pair, map.GridCoords, Character(hash));
        var four = await Spawn(pair, map.GridCoords, profile);
        var plated = await Spawn(pair, map.GridCoords, profile.WithAugments(plating));
        EntityUid human = default;
        await server.WaitPost(() => human = server.System<StationSpawningSystem>()
            .SpawnPlayerMob(map.GridCoords, job: null, Character(null).WithAugmentImplants(implants), station: null));
        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(augments.ReadImplants(human), Is.EquivalentTo(implants));
                Assert.That(augments.ReadImplants(four), Is.Empty);
                Assert.That(augments.Unfitted(four, profile), Is.EquivalentTo(implants));
                Assert.That(augments.ReadImplants(plated), Has.Count.EqualTo(1));
            });

            server.CfgMan.SetCVar(BodyRigCVars.ShapeStats, false);
        });
        var free = await Spawn(pair, map.GridCoords, profile);
        await server.WaitAssertion(() =>
        {
            Assert.That(augments.ReadImplants(free), Is.EquivalentTo(implants));
            server.CfgMan.SetCVar(BodyRigCVars.ShapeStats, true);
            foreach (var mob in new[] { first, human, four, plated, free })
            {
                server.EntMan.DeleteEntity(mob);
            }
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The creator lists a custom body's limbs, offers no styles on it, and shows what it has no limb for.</summary>
    [Test]
    public async Task EditorShowsTheBody()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        var ui = client.ResolveDependency<IUserInterfaceManager>();
        var (hash, rig) = await FourArms(pair);

        await client.WaitAssertion(() =>
        {
            client.System<ClientBodyRigSystem>().Remember(hash, rig);
            var gone = new WGAugmentPlace(WGAugmentSlot.Tail);
            var profile = Character(hash)
                .WithAugments(new Dictionary<WGAugmentPlace, WGAugmentChoice> { [Second] = new(Arm, Style), [new(WGAugmentSlot.LeftHand, 5)] = new(Hand, Style) })
                .WithAugmentImplants(new WGAugmentPick[] { new(Tool, 1) })
                .WithAugmentUnlocks(new ProtoId<WGAugmentPrototype>[] { Hand });

            var editor = new WGAugmentEditor();
            ui.WindowRoot.AddChild(editor);
            try
            {
                editor.SetProfile(profile);
                var limbs = All(editor).OfType<OptionButton>().Single();
                var doll = All(editor).OfType<WGAugmentDoll>().Single();
                Assert.That(limbs.Visible);

                // Each of the body's limbs, the hand it lacks and the prompt.
                Assert.That(limbs.ItemCount, Is.EqualTo(rig.Parts.Count + 2));

                doll.Selected = Second;
                editor.SetProfile(profile);
                var cards = Cards(editor);
                Assert.That(cards.Count(card => card.Pressed), Is.EqualTo(2), "The arm and its implant are lit.");
                Assert.That(All(editor).OfType<WGAugmentStylePicker>(), Is.Empty, "Styles don't show on a custom body.");

                doll.Selected = WGAugmentSlot.LeftArm;
                editor.SetProfile(profile);
                Assert.That(Cards(editor).Count(card => card.Pressed), Is.EqualTo(1), "The first arm is natural and has nothing in it.");

                // Looking at another limb picks nothing.
                Dictionary<WGAugmentPlace, WGAugmentChoice>? changed = null;
                editor.OnAugmentsChanged += (augments, _) => changed = augments;
                doll.Selected = new WGAugmentPlace(WGAugmentSlot.LeftHand, 5);
                editor.SetProfile(profile);
                Assert.That(Cards(editor), Has.Count.EqualTo(1));

                doll.Selected = gone;
                editor.SetProfile(profile);
                Assert.That(doll.Selected, Is.Null, "A limb with nothing picked that the body lacks stays selected.");

                // The same character in its own body keeps what it picked and can look at it.
                doll.Selected = Second;
                editor.SetProfile(profile.WithBodyRig(null));
                Assert.That(limbs.Visible);
                Assert.That(doll.Selected, Is.EqualTo(Second));
                Assert.That(Cards(editor), Has.Count.EqualTo(2), "What is picked for an arm a human lacks isn't listed.");
                Assert.That(changed, Is.Null);

                // The eyes are picked with the head, so what is in them can be taken off a body that draws none.
                var headless = rig.Clone();
                headless.Parts.Find(part => part.Kind == BodyRigKind.Head)!.Kind = BodyRigKind.None;
                client.System<ClientBodyRigSystem>().Remember(BodyRigSystem.Hash(headless), headless);
                doll.Selected = WGAugmentSlot.Head;
                editor.SetProfile(Character(BodyRigSystem.Hash(headless)).WithAugments(new Dictionary<WGAugmentPlace, WGAugmentChoice>
                {
                    [WGAugmentSlot.Eyes] = new("WGAugmentCyberEyes", null),
                }));
                Assert.That(doll.Selected, Is.EqualTo(new WGAugmentPlace(WGAugmentSlot.Head)));
                Assert.That(Cards(editor), Has.Count.EqualTo(1));

                // By its art: every limb can be found on the doll.
                var shape = new WGAugmentBodyShape(rig);
                Assert.That(shape.Masks, Has.Count.EqualTo(rig.Parts.Count));
                Assert.That(shape.Masks.Values.All(mask => mask.Pixels.Count > 0));
                var pixel = shape.Masks[WGAugmentSlot.Head].Pixels[0];
                Assert.That(shape.At(pixel.X, pixel.Y), Is.Not.Null);
                Assert.That(shape.At(-1, 0), Is.Null);
            }
            finally
            {
                editor.Orphan();
            }
        });

        await pair.CleanReturnAsync();
    }

    private static List<WGAugmentRowButton> Cards(Control editor)
    {
        return All(editor).OfType<WGAugmentRowButton>().Where(card => card.ToggleMode).ToList();
    }

    private static IEnumerable<Control> All(Control control)
    {
        return control.Children.SelectMany(child => new[] { child }.Concat(All(child)));
    }
}
