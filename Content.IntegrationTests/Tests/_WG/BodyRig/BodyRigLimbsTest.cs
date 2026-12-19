using System.Collections.Generic;
using System.Linq;
using Content.Client._WG.CharacterStudio;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared._WG.GearMounts;
using Content.Shared.Inventory;
using Content.Server._WG.BodyRig;
using Content.Shared._WG.BodyRig;
using Content.Shared._Shitmed.Body.Events;
using Content.Shared._WG.LimbTargeting;
using Content.Shared._WG.Wolfmed.Consciousness;
using Content.Server.Station.Systems;
using Content.Shared._WG.Wolfmed.Wounds;
using Content.Shared._WG.Biotype;
using Content.Shared.Preferences;
using Robust.Shared.Map;
using Content.Shared.Body.Components;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Movement.Components;
using Content.Shared.Standing;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using ClientBodyRigSystem = Content.Client._WG.BodyRig.BodyRigSystem;
using ServerBodyRigSystem = Content.Server._WG.BodyRig.BodyRigSystem;

namespace Content.IntegrationTests.Tests._WG.BodyRig;

/// <summary>
/// A human given a custom body gets the limbs its parts call for: four arms make four hands, a body of just a torso
/// and a head has no limbs and needs no legs to stand, and a tail can carry the body and hold items. The client draws
/// the body in place of the species' own.
/// </summary>
[TestOf(typeof(ServerBodyRigSystem))]
public sealed class BodyRigLimbsTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    /// <summary>The human template with a second pair of arms and hands, from the client's copy of the human art.</summary>
    private BodyRigData FourArms(BodyRigData human)
    {
        var rig = human.Clone();
        foreach (var arm in new[] { 2, 3 })
        {
            var hand = rig.Parts.FindIndex(p => p.Kind == BodyRigKind.Hand && p.Side == rig.Parts[arm].Side);
            var extraArm = rig.Parts[arm].Clone();
            rig.Parts.Add(extraArm);
            var extraHand = rig.Parts[hand].Clone();
            extraHand.Parent = rig.Parts.Count - 1;
            rig.Parts.Add(extraHand);
        }

        return rig;
    }

    [Test]
    public async Task LimbsFollowTheBody()
    {
        var server = SEntMan.System<ServerBodyRigSystem>();
        var client = CEntMan.System<ClientBodyRigSystem>();
        var bodies = SEntMan.System<SharedBodySystem>();

        var human = await Human();
        var fourArms = FourArms(human);
        var rock = human.Clone();
        rock.Parts.RemoveRange(2, rock.Parts.Count - 2);
        Assert.Multiple(() =>
        {
            Assert.That(BodyRigRules.Validate(fourArms.Clone(), BodyRigRules.Limits.Default), Is.Null);
            Assert.That(BodyRigRules.Validate(rock.Clone(), BodyRigRules.Limits.Default), Is.Null);
        });

        var hash = ServerBodyRigSystem.Hash(fourArms);
        await Client.WaitPost(() => client.Remember(hash, fourArms));

        await Server.WaitAssertion(() =>
        {
            Fit(SPlayer, fourArms);
            var hands = SEntMan.GetComponent<HandsComponent>(SPlayer);
            var arms = bodies.GetBodyChildrenOfType(SPlayer, BodyPartType.Arm).Count();
            Assert.Multiple(() =>
            {
                Assert.That(arms, Is.EqualTo(4));
                Assert.That(hands.Count, Is.EqualTo(4));
                Assert.That(SEntMan.GetComponent<BodyComponent>(SPlayer).RequiredLegs, Is.EqualTo(2));
                Assert.That(SEntMan.GetComponent<BodyRigLimbsComponent>(SPlayer).Parts, Has.Count.EqualTo(fourArms.Parts.Count),
                    "Every part with a role should be tied to a body part.");
            });
        });

        await RunTicks(10);

        await Client.WaitAssertion(() =>
        {
            var sprite = CEntMan.GetComponent<SpriteComponent>(CPlayer);
            var sprites = CEntMan.System<SpriteSystem>();
            Assert.Multiple(() =>
            {
                Assert.That(client.IsWorn(CPlayer), Is.True, "The client doesn't draw the custom body.");
                Assert.That(sprites.LayerMapTryGet((CPlayer, sprite), ClientBodyRigSystem.BodyKey, out _, false), Is.True);
                Assert.That(sprites.LayerMapTryGet((CPlayer, sprite), HumanoidVisualLayers.Chest, out var chest, false)
                            && sprite[chest].Visible, Is.False, "The species' chest still shows.");
            });
        });

        await Server.WaitAssertion(() =>
        {
            server.FitLimbs(SPlayer, ServerBodyRigSystem.Hash(rock), rock);

            Assert.Multiple(() =>
            {
                Assert.That(bodies.GetBodyChildrenOfType(SPlayer, BodyPartType.Arm), Is.Empty);
                Assert.That(bodies.GetBodyChildrenOfType(SPlayer, BodyPartType.Leg), Is.Empty);
                Assert.That(bodies.GetBodyChildrenOfType(SPlayer, BodyPartType.Head).Count(), Is.EqualTo(1),
                    "The head holds the brain and must stay.");
                Assert.That(SEntMan.GetComponent<HandsComponent>(SPlayer).Count, Is.Zero);
                Assert.That(SEntMan.GetComponent<BodyComponent>(SPlayer).RequiredLegs, Is.Zero);
                Assert.That(SEntMan.Deleted(SPlayer), Is.False);
            });
        });
    }

    /// <summary>
    /// A body that walks on one tail, which also holds things: it stands and has a hand in the tail, and losing the
    /// tail drops what it held and brings the body down.
    /// </summary>
    [Test]
    public async Task TailCarriesAndHolds()
    {
        var bodies = SEntMan.System<SharedBodySystem>();
        var hands = SEntMan.System<SharedHandsSystem>();
        var standing = SEntMan.System<StandingStateSystem>();

        // Legs and feet go; a tail hangs from the torso in their place.
        var rig = await Human();
        RemoveLegs(rig);
        rig.Parts[AddPart(rig, BodyRigKind.Tail)].Abilities = BodyRigAbility.Moves | BodyRigAbility.Holds;
        Assert.That(BodyRigRules.Validate(rig.Clone(), BodyRigRules.Limits.Default), Is.Null);

        EntityUid tail = default;
        EntityUid item = default;
        const string tailHand = "body_part_slot_tail";
        await Server.WaitAssertion(() =>
        {
            // Not a human's speed, so a tail that took the default instead of the species' legs shows.
            foreach (var (leg, _) in bodies.GetBodyChildrenOfType(SPlayer, BodyPartType.Leg))
            {
                SEntMan.GetComponent<MovementBodyPartComponent>(leg).SprintSpeed = 3f;
            }

            Fit(SPlayer, rig);
            var body = SEntMan.GetComponent<BodyComponent>(SPlayer);
            tail = bodies.GetBodyChildrenOfType(SPlayer, BodyPartType.Tail).Single().Id;
            Assert.Multiple(() =>
            {
                Assert.That(bodies.GetBodyChildrenOfType(SPlayer, BodyPartType.Leg), Is.Empty);
                Assert.That(body.RequiredLegs, Is.EqualTo(1));
                Assert.That(body.LegEntities, Is.EquivalentTo(new[] { tail }), "The tail should carry the body.");
                Assert.That(standing.IsDown(SPlayer), Is.False);
                Assert.That(SEntMan.GetComponent<HandsComponent>(SPlayer).Count, Is.EqualTo(3));
                Assert.That(hands.TryGetHand(SPlayer, tailHand, out _), Is.True, "The tail should hold things.");
            });

            item = SEntMan.SpawnAttachedTo("Crowbar", SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates);
            Assert.That(hands.TryPickup(SPlayer, item, tailHand), Is.True);
        });

        // Wolfmed looks at the legs on its own clock, so standing has to last.
        await RunSeconds(5);

        await Server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(standing.IsDown(SPlayer), Is.False, "A body that moves on a tail shouldn't count as legless.");
                Assert.That(SEntMan.HasComponent<WolfmedDownedComponent>(SPlayer), Is.False);
                Assert.That(SEntMan.GetComponent<MovementSpeedModifierComponent>(SPlayer).BaseSprintSpeed, Is.EqualTo(3f).Within(0.01f),
                    "The tail should move the body at its species' speed.");
                Assert.That(hands.IsHolding(SPlayer, item), Is.True);
            });

            // A tail switched off by its wounds neither carries nor holds, until it is switched on again.
            var off = new BodyPartEnableChangedEvent(false);
            SEntMan.EventBus.RaiseLocalEvent(tail, ref off);
            Assert.Multiple(() =>
            {
                Assert.That(SEntMan.GetComponent<BodyComponent>(SPlayer).LegEntities, Is.Empty);
                Assert.That(hands.TryGetHand(SPlayer, tailHand, out _), Is.False);
            });

            var on = new BodyPartEnableChangedEvent(true);
            SEntMan.EventBus.RaiseLocalEvent(tail, ref on);
            Assert.Multiple(() =>
            {
                Assert.That(SEntMan.GetComponent<BodyComponent>(SPlayer).LegEntities, Does.Contain(tail));
                Assert.That(hands.TryGetHand(SPlayer, tailHand, out _), Is.True);
            });

            hands.TryPickup(SPlayer, item, tailHand);
        });

        await RunSeconds(5);

        await Server.WaitAssertion(() =>
        {
            Assert.That(hands.IsHolding(SPlayer, item), Is.True);
            var torso = SEntMan.GetComponent<BodyComponent>(SPlayer).RootContainer.ContainedEntity!.Value;
            Assert.That(bodies.DetachPart(torso, "tail", tail), Is.True);

            var body = SEntMan.GetComponent<BodyComponent>(SPlayer);
            Assert.Multiple(() =>
            {
                Assert.That(body.LegEntities, Is.Empty);
                Assert.That(standing.IsDown(SPlayer), Is.True, "Losing the only thing it walks on should bring it down.");
                Assert.That(hands.TryGetHand(SPlayer, tailHand, out _), Is.False);
                Assert.That(hands.IsHolding(SPlayer, item), Is.False, "The lost tail should drop what it held.");
                Assert.That(SEntMan.GetComponent<HandsComponent>(SPlayer).Count, Is.EqualTo(2));
            });
        });
    }

    /// <summary>Giving up a custom body takes back the hands and the footing its parts gave.</summary>
    [Test]
    public async Task DroppingTheBodyTakesItsAbilitiesBack()
    {
        var bodies = SEntMan.System<SharedBodySystem>();
        var hands = SEntMan.System<SharedHandsSystem>();

        var rig = await Human();
        rig.Parts[AddPart(rig, BodyRigKind.Tail)].Abilities = BodyRigAbility.Moves | BodyRigAbility.Holds;
        await Server.WaitAssertion(() =>
        {
            Fit(SPlayer, rig);
            var tail = bodies.GetBodyChildrenOfType(SPlayer, BodyPartType.Tail).Single().Id;
            Assert.That(SEntMan.GetComponent<BodyComponent>(SPlayer).LegEntities, Does.Contain(tail));

            var loaded = new BodyRigApplyEvent(HumanoidCharacterProfile.DefaultWithSpecies("Human"));
            SEntMan.EventBus.RaiseLocalEvent(SPlayer, ref loaded);
            Assert.Multiple(() =>
            {
                Assert.That(SEntMan.GetComponent<BodyComponent>(SPlayer).LegEntities, Does.Not.Contain(tail));
                Assert.That(hands.TryGetHand(SPlayer, "body_part_slot_tail", out _), Is.False);
                Assert.That(SEntMan.HasComponent<BodyRigLimbsComponent>(SPlayer), Is.False);
            });
        });
    }

    /// <summary>A body an admin takes off leaves nothing behind that would never be taken back, and its wearer on its feet.</summary>
    [Test]
    public async Task TakingTheBodyOffTakesItsAbilitiesBack([Values] bool legs)
    {
        var server = SEntMan.System<ServerBodyRigSystem>();
        var bodies = SEntMan.System<SharedBodySystem>();
        var hands = SEntMan.System<SharedHandsSystem>();

        var rig = await Human();
        if (!legs)
            RemoveLegs(rig);

        var added = AddPart(rig, BodyRigKind.Tail);
        rig.Parts[added].Abilities = BodyRigAbility.Moves | BodyRigAbility.Holds;
        rig.Parts[added].Mount = "WGGearMountPack";
        var slot = WGGearMount.SlotName(added, "WGGearMountPack");

        EntityUid tail = default;
        await Server.WaitAssertion(() =>
        {
            Fit(SPlayer, rig);
            tail = bodies.GetBodyChildrenOfType(SPlayer, BodyPartType.Tail).Single().Id;
            Assert.That(SEntMan.System<InventorySystem>().HasSlot(SPlayer, slot), Is.True);
            Assert.That(hands.TryGetHand(SPlayer, "body_part_slot_tail", out _), Is.True);
            // A lost arm leaves a socket open.
            var arm = bodies.GetBodyChildrenOfType(SPlayer, BodyPartType.Arm).First().Id;
            SEntMan.System<SharedTransformSystem>().DetachEntity(arm, SEntMan.GetComponent<TransformComponent>(arm));
        });
        await RunTicks(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(bodies.GetBodyChildren(SPlayer).Any(part => SEntMan.HasComponent<BodyRigSocketsComponent>(part.Id)), Is.True);
            server.TakeOff((SPlayer, SEntMan.GetComponent<HumanoidAppearanceComponent>(SPlayer)));
        });
        await RunTicks(10);
        await Server.WaitAssertion(() =>
        {
            var body = SEntMan.GetComponent<BodyComponent>(SPlayer);
            Assert.Multiple(() =>
            {
                Assert.That(SEntMan.GetComponent<HumanoidAppearanceComponent>(SPlayer).BodyRig, Is.Null);
                Assert.That(SEntMan.EntityExists(tail), Is.True, "The limbs stay.");
                Assert.That(body.LegEntities, Does.Not.Contain(tail));
                Assert.That(body.RequiredLegs, Is.EqualTo(legs ? 2 : 0));
                Assert.That(hands.TryGetHand(SPlayer, "body_part_slot_tail", out _), Is.False);
                Assert.That(SEntMan.System<InventorySystem>().HasSlot(SPlayer, slot), Is.False);
                Assert.That(bodies.GetBodyChildren(SPlayer).Any(part => SEntMan.HasComponent<BodyRigSocketsComponent>(part.Id)), Is.False);
                Assert.That(SEntMan.HasComponent<BodyRigLimbsComponent>(SPlayer), Is.False);
                Assert.That(SEntMan.System<StandingStateSystem>().IsDown(SPlayer), Is.False, "It doesn't fall for good.");
            });
        });
    }

    private async Task<BodyRigData> Human()
    {
        BodyRigData rig = default!;
        await Client.WaitPost(() => rig = CEntMan.System<ClientBodyRigSystem>().Template("Human", Sex.Male)!.Clone());
        return rig;
    }

    private static int AddPart(BodyRigData rig, BodyRigKind kind, int parent = 0)
    {
        rig.Parts.Add(new BodyRigPart { Name = $"own {kind}", Kind = kind, Parent = parent, Pixels = (byte[]) rig.Parts[0].Pixels.Clone() });
        return rig.Parts.Count - 1;
    }

    private static void RemoveLegs(BodyRigData rig)
    {
        for (var i = rig.Parts.Count - 1; i >= 0; i--)
        {
            if (rig.Parts[i].Kind is BodyRigKind.Leg or BodyRigKind.Foot)
                StudioBody.Remove(rig, i);
        }
    }

    private void Fit(EntityUid uid, BodyRigData rig)
    {
        var humanoid = SEntMan.GetComponent<HumanoidAppearanceComponent>(uid);
        humanoid.BodyRig = ServerBodyRigSystem.Hash(rig);
        SEntMan.Dirty(uid, humanoid);
        SEntMan.System<ServerBodyRigSystem>().FitLimbs(uid, humanoid.BodyRig, rig);
    }

    /// <summary>
    /// A body that lies there since its only carrier went gets up at its own speed when the body comes off: at once, or
    /// if it has lain there long enough to be downed, when that is over.
    /// </summary>
    [Test]
    public async Task TakingTheBodyOffStandsTheFallenUp([Values] bool downed)
    {
        var bodies = SEntMan.System<SharedBodySystem>();
        var standing = SEntMan.System<StandingStateSystem>();
        var rig = await Human();
        RemoveLegs(rig);
        var tail = AddPart(rig, BodyRigKind.Tail);
        rig.Parts[tail].Abilities = BodyRigAbility.Moves;
        var speed = 0f;
        await Server.WaitAssertion(() =>
        {
            Fit(SPlayer, rig);
            speed = SEntMan.GetComponent<MovementSpeedModifierComponent>(SPlayer).BaseSprintSpeed;
            Assert.That(speed, Is.GreaterThan(2f));
            // Let it be as it was for a while, so it is known to have had something to stand on.
        });
        await RunSeconds(1);
        await Server.WaitAssertion(() =>
        {
            // Switched off rather than cut off, which might leave it in too much pain to get up.
            var off = new BodyPartEnableChangedEvent(false);
            SEntMan.EventBus.RaiseLocalEvent(bodies.GetBodyChildrenOfType(SPlayer, BodyPartType.Tail).Single().Id, ref off);
            Assert.That(standing.IsDown(SPlayer), Is.True, "Nothing carries it.");
            if (!downed)
                TakeOff();
        });

        if (downed)
        {
            await RunSeconds(1);
            await Server.WaitAssertion(() =>
            {
                Assert.That(SEntMan.HasComponent<WolfmedDownedComponent>(SPlayer), Is.True);
                TakeOff();
            });
            await RunSeconds(4);
            await Server.WaitAssertion(AssertUp);
        }

        void TakeOff()
        {
            var arm = bodies.GetBodyChildrenOfType(SPlayer, BodyPartType.Arm).First().Id;
            var plain = SEntMan.GetComponent<MetaDataComponent>(arm).EntityPrototype!.Name;
            Assert.That(SEntMan.HasComponent<WGLimbComponent>(arm), Is.True);
            SEntMan.System<MetaDataSystem>().SetEntityName(arm, "own arm");
            SEntMan.System<ServerBodyRigSystem>().TakeOff((SPlayer, SEntMan.GetComponent<HumanoidAppearanceComponent>(SPlayer)));
            Assert.Multiple(() =>
            {
                if (!downed)
                    AssertUp();
                Assert.That(SEntMan.GetComponent<BodyComponent>(SPlayer).RequiredLegs, Is.Zero);
                Assert.That(SEntMan.GetComponent<MovementSpeedModifierComponent>(SPlayer).BaseSprintSpeed, Is.EqualTo(speed).Within(0.01f));
                Assert.That(SEntMan.HasComponent<WGLimbComponent>(arm), Is.False);
                Assert.That(SEntMan.GetComponent<MetaDataComponent>(arm).EntityName, Is.EqualTo(plain));
            });
        }

        void AssertUp()
        {
            Assert.That(standing.IsDown(SPlayer), Is.False);
        }
    }

    /// <summary>An arm with two hands loses and regains both, and one that is switched off itself stays off.</summary>
    [Test]
    public async Task EveryHandOfAnArmGoesWithIt()
    {
        var bodies = SEntMan.System<SharedBodySystem>();
        var rig = await Human();
        var hand = rig.Parts.FindIndex(part => part.Kind == BodyRigKind.Hand);
        var extra = rig.Parts[hand].Clone();
        extra.Name = "second";
        rig.Parts.Add(extra);
        await Server.WaitAssertion(() =>
        {
            Fit(SPlayer, rig);
            var shows = SEntMan.GetComponent<BodyRigLimbsComponent>(SPlayer).Shows;
            var arm = shows[rig.Parts[hand].Parent];
            int Hands() => SEntMan.GetComponent<HandsComponent>(SPlayer).Count;

            void Enable(EntityUid part, bool enabled)
            {
                var ev = new BodyPartEnableChangedEvent(enabled);
                SEntMan.EventBus.RaiseLocalEvent(part, ref ev);
            }

            Assert.That(Hands(), Is.EqualTo(3));
            Enable(arm, false);
            Assert.That(Hands(), Is.EqualTo(1), "One of its hands still works.");
            Enable(arm, true);
            Assert.That(Hands(), Is.EqualTo(3), "One of its hands doesn't work again.");

            Enable(shows[rig.Parts.Count - 1], false);
            Assert.That(Hands(), Is.EqualTo(2));
            Enable(arm, false);
            Enable(arm, true);
            Assert.That(Hands(), Is.EqualTo(2), "A hand that is off came back with its arm.");
        });
    }

    /// <summary>Which of a zone's limbs is which is decided on the client as on the server.</summary>
    [Test]
    public async Task ClientsKnowTheLimbs()
    {
        var rig = FourArms(await Human());
        await Server.WaitPost(() => Fit(SPlayer, rig));
        await RunTicks(10);
        var limbs = new List<(NetEntity, int, float)>();
        await Server.WaitPost(() =>
        {
            foreach (var part in SEntMan.GetComponent<BodyRigLimbsComponent>(SPlayer).Shows.Values)
            {
                var limb = SEntMan.GetComponent<WGLimbComponent>(part);
                limbs.Add((SEntMan.GetNetEntity(part), limb.Order, limb.Size));
            }
        });
        Assert.That(limbs, Has.Count.EqualTo(rig.Parts.Count));
        await Client.WaitAssertion(() => Assert.Multiple(() =>
        {
            foreach (var (part, order, size) in limbs)
            {
                var limb = CEntMan.GetComponent<WGLimbComponent>(CEntMan.GetEntity(part));
                Assert.That((limb.Order, limb.Size), Is.EqualTo((order, size)));
            }
        }));
    }

    /// <summary>A body that is just a torso is a custom one like any other, so nothing it has no place for goes on it.</summary>
    [Test]
    public async Task TorsosHaveSockets()
    {
        var rig = await Human();
        rig.Parts.RemoveRange(1, rig.Parts.Count - 1);
        rig.Parts[0].Parent = -1;
        await Server.WaitAssertion(() =>
        {
            Fit(SPlayer, rig);
        });
        await RunTicks(5);
        await Server.WaitAssertion(() =>
        {
            var torso = SEntMan.GetComponent<BodyComponent>(SPlayer).RootContainer.ContainedEntity!.Value;
            Assert.That(SEntMan.TryGetComponent<BodyRigSocketsComponent>(torso, out var sockets), Is.True);
            Assert.That(sockets!.Open, Is.Empty);
        });
    }

    /// <summary>What a chassis is given to go with its custom body is a chassis' too.</summary>
    [Test]
    public async Task ChassisGetChassisLimbs()
    {
        var rig = await Human();
        AddPart(rig, BodyRigKind.Tail);
        var segment = AddPart(rig, BodyRigKind.Segment);
        rig.Parts.Where(part => part.Kind == BodyRigKind.Leg).ToList().ForEach(leg => leg.Parent = segment);
        Assert.That(BodyRigRules.Validate(rig, BodyRigRules.Limits.Default), Is.Null);
        EntityUid synthetic = default;
        await Server.WaitAssertion(() =>
        {
            var profile = HumanoidCharacterProfile.RandomWithSpecies("Human").WithBiotype(WGBiotype.Synthetic);
            synthetic = SEntMan.System<StationSpawningSystem>()
                .SpawnPlayerMob(SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates, null, profile, null);
            var traits = SEntMan.System<WolfmedWoundTraitSystem>();
            Fit(synthetic, rig);
            Fit(SPlayer, rig);
            foreach (var (uid, chassis) in new[] { (synthetic, true), (SPlayer, false) })
            {
                var limbs = SEntMan.System<SharedBodySystem>().GetBodyChildren(uid).ToList();
                Assert.That(limbs.Select(l => l.Component.PartType), Is.SupersetOf(new[] { BodyPartType.Tail, BodyPartType.Segment }));
                Assert.That(limbs.Select(l => traits.IsMechanical(l.Id)), Has.All.EqualTo(chassis));
            }

            SEntMan.DeleteEntity(synthetic);
        });
    }

    /// <summary>A body that is refused costs its sender the wait between two, as checking it is the work.</summary>
    [Test]
    public async Task RefusedSavesCount()
    {
        var client = CEntMan.System<ClientBodyRigSystem>();
        var answers = new List<string>();
        void Answered(BodyRigSaveResultEvent ev) => answers.Add(ev.Error);

        await Client.WaitPost(() =>
        {
            client.SaveAnswered += Answered;
            client.Save(0, "bad", new BodyRigData());
            client.Save(0, "bad", new BodyRigData());
        });
        for (var i = 0; i < 40 && answers.Count < 2; i++)
        {
            await RunTicks(5);
        }

        await Client.WaitPost(() => client.SaveAnswered -= Answered);
        Assert.That(answers, Has.Count.EqualTo(2));
        Assert.That(answers.Count(a => a == "wg-body-rig-error-cooldown"), Is.EqualTo(1), string.Join(", ", answers));
        Assert.That(answers, Has.None.Null);
    }

    /// <summary>A body larger than the server takes is refused with its size, which the error shows with the limit.</summary>
    [Test]
    public async Task TooLargeSaysSize()
    {
        var client = CEntMan.System<ClientBodyRigSystem>();
        var rig = await Human();
        BodyRigSaveResultEvent answer = null;
        void Answered(BodyRigSaveResultEvent ev) => answer = ev;

        try
        {
            await Server.WaitPost(() => Server.CfgMan.SetCVar(BodyRigCVars.MaxSizeKib, 1));
            await RunTicks(5);
            await Client.WaitPost(() =>
            {
                client.SaveAnswered += Answered;
                client.Save(0, "too large", rig);
            });
            for (var i = 0; i < 80 && answer == null; i++)
            {
                await RunTicks(5);
            }

            Assert.That(answer, Is.Not.Null);
            Assert.That(answer!.Error, Is.EqualTo("wg-body-rig-error-size"));
            Assert.That(answer.Size, Is.GreaterThan(1024));
            await Client.WaitAssertion(() => Assert.That(client.ErrorText(answer),
                Is.EqualTo(Loc.GetString("wg-body-rig-error-size", ("size", (answer.Size + 1023) / 1024), ("maxsize", 1)))));
        }
        finally
        {
            await Client.WaitPost(() => client.SaveAnswered -= Answered);
            await Server.WaitPost(() => Server.CfgMan.SetCVar(BodyRigCVars.MaxSizeKib, BodyRigCVars.MaxSizeKib.DefaultValue));
            await RunTicks(5);
        }
    }

    /// <summary>What was looked up before it was saved is found after, a blocked one isn't, and comes off paused bodies too.</summary>
    [Test]
    public async Task BodiesAreReadAnew()
    {
        var server = SEntMan.System<ServerBodyRigSystem>();
        var client = CEntMan.System<ClientBodyRigSystem>();
        var rig = await Human();
        AddPart(rig, BodyRigKind.Tail);
        rig.Parts[^1].Name = Guid.NewGuid().ToString("N")[..8];
        var hash = ServerBodyRigSystem.Hash(rig);

        async Task<T> Run<T>(Func<Task<T>> start)
        {
            Task<T> task = default!;
            await Server.WaitPost(() => task = start());
            for (var i = 0; i < 80 && !task.IsCompleted; i++)
            {
                await RunTicks(5);
            }

            return await task;
        }

        Assert.That(await Run(() => server.GetBody(hash)), Is.Null);
        string error = "unanswered";
        void Answered(BodyRigSaveResultEvent ev) => error = ev.Error;
        await Client.WaitPost(() =>
        {
            client.SaveAnswered += Answered;
            client.Save(0, "read anew", rig);
        });
        for (var i = 0; i < 80 && error == "unanswered"; i++)
        {
            await RunTicks(5);
        }

        await Client.WaitPost(() => client.SaveAnswered -= Answered);
        Assert.That(error, Is.Null);
        var stored = await Run(() => server.GetBody(hash));
        Assert.That(stored, Is.Not.Null, "It is still thought not to be there.");
        Assert.Multiple(() =>
        {
            Assert.That(stored!.Parts.Select(p => p.Area), Is.EqualTo(rig.Parts.Select(BodyRigRules.SolidPixels)));
            Assert.That(stored.Parts.Select(p => p.Pixels), Has.All.Empty, "The server keeps art it never draws.");
        });

        EntityUid paused = default;
        MapId map = default;
        await Server.WaitPost(() =>
        {
            var maps = SEntMan.System<SharedMapSystem>();
            maps.CreateMap(out map);
            paused = SEntMan.Spawn("MobHuman", new MapCoordinates(0, 0, map));
            SEntMan.GetComponent<HumanoidAppearanceComponent>(paused).BodyRig = hash;
            maps.SetPaused(map, true);
        });
        Assert.That(await Run(() => server.SetBlocked(hash, true, "test")), Is.True);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<MetaDataComponent>(paused).EntityPaused, Is.True);
            Assert.That(SEntMan.GetComponent<HumanoidAppearanceComponent>(paused).BodyRig, Is.Null);
        });
        Assert.That(await Run(() => server.GetBody(hash)), Is.Null, "A blocked body is still given out.");

        // Nobody is left wearing what they can't be given.
        EntityUid late = default;
        await Server.WaitPost(() =>
        {
            late = SEntMan.SpawnAttachedTo("MobHuman", SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates);
            SEntMan.System<SharedHumanoidAppearanceSystem>()
                .LoadProfile(late, HumanoidCharacterProfile.DefaultWithSpecies("Human").WithBodyRig(hash));
        });
        for (var i = 0; i < 80 && SEntMan.GetComponent<HumanoidAppearanceComponent>(late).BodyRig != null; i++)
        {
            await RunTicks(5);
        }

        Assert.That(SEntMan.GetComponent<HumanoidAppearanceComponent>(late).BodyRig, Is.Null);
        await Server.WaitPost(() => SEntMan.DeleteEntity(late));
        await Run(() => server.SetBlocked(hash, false, "test"));
        Assert.That(await Run(() => server.GetBody(hash)), Is.Not.Null);
        await Server.WaitPost(() => SEntMan.System<SharedMapSystem>().DeleteMap(map));
        var entry = client.Library!.Single(e => e.Hash == hash);
        await Client.WaitPost(() => client.Delete(entry.Id));
        await RunTicks(10);
    }

    /// <summary>Every species gives a body the server would accept, whatever its own art looks like.</summary>
    [Test]
    public async Task EverySpeciesTemplateIsValid()
    {
        var client = CEntMan.System<ClientBodyRigSystem>();
        await Client.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                foreach (var species in Client.ProtoMan.EnumeratePrototypes<SpeciesPrototype>())
                {
                    foreach (var sex in species.Sexes)
                    {
                        var rig = client.Template(species.ID, sex);
                        Assert.That(rig, Is.Not.Null, species.ID);
                        Assert.That(BodyRigRules.Validate(rig, BodyRigRules.Limits.Default), Is.Null, $"{species.ID} {sex}");
                    }
                }
            });
        });
    }
}
