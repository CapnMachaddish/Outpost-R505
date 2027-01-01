using System.Collections.Generic;
using System.Linq;
using Content.Client._Shitmed.UserInterface.Systems.Targeting;
using Content.Client._Shitmed.UserInterface.Systems.Targeting.Widgets;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server._WG.BodyRig;
using Content.Server.Medical;
using Content.Shared._Onyx.Wounds;
using Content.Shared._Shitmed.Targeting;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.LimbTargeting;
using Content.Shared._WG.Wolfmed.Targeting;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Humanoid;
using Robust.Client.UserInterface;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;
using ClientBodyRigSystem = Content.Client._WG.BodyRig.BodyRigSystem;
using ServerBodyRigSystem = Content.Server._WG.BodyRig.BodyRigSystem;

namespace Content.IntegrationTests.Tests._WG.LimbTargeting;

/// <summary>
/// A body with two legs a side and a tail: aiming at a zone hits any of its limbs, or the one picked; treatments go to
/// the limb they are for, and the analyzer and the status doll tell the limbs apart.
/// </summary>
[TestOf(typeof(WGLimbTargeting))]
public sealed class LimbTargetingTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    private WoundTargetResolver _targets = default!;
    private SharedBodySystem _bodies = default!;
    private WoundDamageRoutingSystem _routing = default!;

    /// <summary>The player's legs on the left, then its tail.</summary>
    private EntityUid _first;
    private EntityUid _second;
    private EntityUid _tail;

    private BodyRigData _rig = default!;

    public override async Task Setup()
    {
        await base.Setup();
        _targets = SEntMan.System<WoundTargetResolver>();
        _bodies = SEntMan.System<SharedBodySystem>();
        _routing = SEntMan.System<WoundDamageRoutingSystem>();
        var server = SEntMan.System<ServerBodyRigSystem>();
        var client = CEntMan.System<ClientBodyRigSystem>();

        BodyRigData human = default!;
        await Client.WaitPost(() => human = client.Template("Human", Sex.Male)!);
        Assert.That(human, Is.Not.Null, "The client couldn't read the human art.");
        var rig = _rig = human.Clone();
        foreach (var side in new[] { BodyRigSide.Left, BodyRigSide.Right })
        {
            var leg = rig.Parts.First(p => p.Kind == BodyRigKind.Leg && p.Side == side);
            leg.Name = $"front {side} leg";
            var rear = leg.Clone();
            rear.Name = $"rear [bold]{side} leg";
            rig.Parts.Add(rear);
        }

        var tail = rig.Parts[4].Clone();
        tail.Kind = BodyRigKind.Tail;
        tail.Side = BodyRigSide.Middle;
        tail.Name = "tail";
        rig.Parts.Add(tail);
        Assert.That(BodyRigRules.Validate(rig, BodyRigRules.Limits.Default), Is.Null);

        await Server.WaitAssertion(() =>
        {
            server.FitLimbs(SPlayer, ServerBodyRigSystem.Hash(rig), rig);
            var legs = _targets.GetLimbs(SPlayer, TargetBodyPart.LeftLeg);
            Assert.That(legs, Has.Count.EqualTo(2));
            (_first, _second) = (legs[0], legs[1]);
            _tail = _bodies.GetBodyChildrenOfType(SPlayer, BodyPartType.Tail).Single().Id;
        });
    }

    private void Hurt(EntityUid part, string type, float amount)
    {
        var damage = new DamageSpecifier(Server.ResolveDependency<IPrototypeManager>().Index<DamageTypePrototype>(type), amount);
        Assert.That(_routing.TryApplyPartDamage(SPlayer, part, damage, ignoreResistances: true), Is.True);
    }

    private TargetingComponent Aim(TargetBodyPart zone, byte limb = 0)
    {
        var targeting = SEntMan.GetComponent<TargetingComponent>(SPlayer);
        targeting.Target = zone;
        targeting.Limb = limb;
        return targeting;
    }

    /// <summary>A limb drawn as a speck beside a large one takes a quarter of the hits on their zone.</summary>
    [Test]
    public async Task TinyLimbsAreHit()
    {
        await Server.WaitAssertion(() =>
        {
            SEntMan.GetComponent<WGLimbComponent>(_first).Size = 1;
            SEntMan.GetComponent<WGLimbComponent>(_second).Size = 5000;
            var hits = 0;
            for (var i = 0; i < 2000; i++)
            {
                Assert.That(_targets.TryResolve(SPlayer, TargetBodyPart.LeftLeg, null, out var part), Is.True);
                if (part == _first)
                    hits++;
            }

            Assert.That(hits, Is.InRange(380, 620));
        });
    }

    [Test]
    public async Task AimReachesEveryLimb()
    {
        await Server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(SEntMan.GetComponent<MetaDataComponent>(_first).EntityName, Is.EqualTo("front Left leg"));
                Assert.That(SEntMan.GetComponent<MetaDataComponent>(_second).EntityName, Is.EqualTo("rear boldLeft leg"),
                    "A name can't carry markup.");
                Assert.That(_targets.GetLimbs(SPlayer, TargetBodyPart.Groin), Is.EqualTo(new[] { _tail, Torso }));
                Assert.That(_targets.GetMatchingParts(SPlayer, TargetBodyPart.All), Does.Contain(_tail));
            });

            Assert.Multiple(() =>
            {
                Assert.That(Hits(TargetBodyPart.LeftLeg, 0), Is.EquivalentTo(new[] { _first, _second }), "Aiming at any limb hits each of them.");
                Assert.That(Hits(TargetBodyPart.LeftLeg, 1), Is.EquivalentTo(new[] { _first }));
                Assert.That(Hits(TargetBodyPart.LeftLeg, 2), Is.EquivalentTo(new[] { _second }));
                Assert.That(Hits(TargetBodyPart.LeftLeg, 4), Is.EquivalentTo(new[] { _second }), "A number it lacks is the last it has.");
                Assert.That(Hits(TargetBodyPart.Groin, 0), Is.EquivalentTo(new[] { _tail, Torso }));
                Assert.That(Hits(TargetBodyPart.Groin, 1), Is.EquivalentTo(new[] { _tail }));
                Assert.That(Hits(TargetBodyPart.Torso, 0), Is.EquivalentTo(new[] { Torso }));
            });

            // A hit named by zone follows the attacker's pick, and one pinned to a limb, as surgery's are, ignores it.
            var damageable = SEntMan.System<DamageableSystem>();
            var blunt = new DamageSpecifier(Server.ResolveDependency<IPrototypeManager>().Index<DamageTypePrototype>("Blunt"), 4);
            FixedHit(2, null, _second);
            FixedHit(2, _first, _first);

            void FixedHit(byte limb, EntityUid? exact, EntityUid expected)
            {
                Aim(TargetBodyPart.LeftLeg, limb);
                var before = SEntMan.GetComponent<DamageableComponent>(expected).TotalDamage;
                _targets.Exact = exact;
                damageable.TryChangeDamage(SPlayer, blunt, true, origin: SPlayer, targetPart: TargetBodyPart.LeftLeg);
                _targets.Exact = null;
                Assert.That(SEntMan.GetComponent<DamageableComponent>(expected).TotalDamage, Is.GreaterThan(before));
            }
        });
    }

    [Test]
    public async Task TreatmentsFindTheirLimb()
    {
        await Server.WaitAssertion(() =>
        {
            Hurt(_first, "Blunt", 4);
            Hurt(_second, "Blunt", 9);

            EntityUid Resolve(byte limb, Func<EntityUid, bool> canTreat)
            {
                Aim(TargetBodyPart.LeftLeg, limb);
                Assert.That(_targets.TryResolveTreatment(SPlayer, SPlayer, canTreat, out var part), Is.True);
                return part;
            }

            Assert.Multiple(() =>
            {
                Assert.That(Resolve(0, null), Is.EqualTo(_second), "Any is the worst hurt.");
                Assert.That(Resolve(0, limb => limb == _first), Is.EqualTo(_first), "of those the item can treat,");
                Assert.That(Resolve(0, _ => false), Is.EqualTo(_first), "or the zone's own when it can treat none.");
                Assert.That(Resolve(1, null), Is.EqualTo(_first), "A pick is kept.");
                Assert.That(Resolve(2, limb => limb == _first), Is.EqualTo(_second), "A pick is kept even if it can't be treated.");
            });

            var damage = SEntMan.GetComponent<TargetingComponent>(SPlayer).BodyStatus;
            Assert.That(damage[TargetBodyPart.LeftLeg], Is.EqualTo(_bodies.GetBodyPartStatus(SPlayer)[TargetBodyPart.LeftLeg]),
                "The status doll shows the worst of the limbs, also after a hit on the other.");
        });
    }

    private HashSet<EntityUid> Hits(TargetBodyPart zone, byte limb = 0)
    {
        var hit = new HashSet<EntityUid>();
        for (var i = 0; i < 200; i++)
        {
            Assert.That(_targets.TryResolve(SPlayer, zone, null, out var part, limb), Is.True);
            hit.Add(part);
        }

        return hit;
    }

    private EntityUid Torso => _bodies.GetBodyChildrenOfType(SPlayer, BodyPartType.Torso).Single().Id;

    /// <summary>A limb keeps its number when another is lost, and fire on the lost one doesn't move on to the next.</summary>
    [Test]
    public async Task NumbersStay()
    {
        await Server.WaitAssertion(() =>
        {
            _bodies.DetachPart(_bodies.GetParentPartAndSlotOrNull(_first)!.Value.Parent, _bodies.GetParentPartAndSlotOrNull(_first)!.Value.Slot, _first);
            Hurt(_second, "Slash", 12);
            Aim(TargetBodyPart.LeftLeg, 1);
            Assert.Multiple(() =>
            {
                Assert.That(Hits(TargetBodyPart.LeftLeg), Is.EquivalentTo(new[] { _second }));
                Assert.That(Hits(TargetBodyPart.LeftLeg, 1), Is.EquivalentTo(new[] { Torso }), "What it hung from.");
                Assert.That(Hits(TargetBodyPart.LeftLeg, 2), Is.EquivalentTo(new[] { _second }));
                Assert.That(_targets.TryResolveTreatment(SPlayer, SPlayer, null, out var stump), Is.True);
                Assert.That(stump, Is.EqualTo(Torso));
                Assert.That(_targets.NumberOf(SPlayer, _second, TargetBodyPart.LeftLeg), Is.EqualTo(2));
                Assert.That(SEntMan.System<HealthAnalyzerSystem>().BuildWoundDiagnostics(SPlayer)!.Limbs!
                    .Single(l => l.Zone == TargetBodyPart.LeftLeg).Limb, Is.EqualTo(2));
            });
        });

        await RunTicks(10);
        await Client.WaitAssertion(() =>
        {
            var ui = Client.ResolveDependency<IUserInterfaceManager>().GetUIController<TargetingUIController>();
            Assert.Multiple(() =>
            {
                Assert.That(ui.WgNames(CPlayer, TargetBodyPart.LeftLeg, 1), Is.EqualTo("front Left leg is missing. Aim: Torso"));
                Assert.That(ui.WgNames(CPlayer, TargetBodyPart.LeftLeg, 2), Is.EqualTo("rear boldLeft leg"));
                Assert.That(ui.WgNames(CPlayer, TargetBodyPart.RightLeg, 0), Is.EqualTo("front Right leg\nrear boldRight leg"));
                Assert.That(ui.WgNames(CPlayer, TargetBodyPart.Head, 0), Is.EqualTo("Head"));
            });

            // Written over the doll while the body is under the cursor, and not otherwise.
            var doll = new TargetingControl();
            doll.WgShowAim(TargetBodyPart.LeftLeg, 2, "rear");
            Assert.That(doll.WgText, Is.EqualTo("Left leg 2\nrear"));
            doll.WgShowAim(TargetBodyPart.LeftLeg, 0, null);
            Assert.That(doll.WgText, Is.Empty);
            doll.WgShowAim(TargetBodyPart.LeftArm, 0, "foreleg");
            Assert.That(doll.WgText, Is.EqualTo("Left arm\nforeleg"));
        });
    }

    /// <summary>Where a body has no arms or legs, aiming at them hits what holds things or carries it on that side.</summary>
    [Test]
    public async Task LimbsAnswerForWhatTheyDo()
    {
        var server = SEntMan.System<ServerBodyRigSystem>();
        await Server.WaitAssertion(() =>
        {
            // No arms, and forelegs that hold; the tail in the middle holds too, and is on both sides.
            var rig = _rig.Clone();
            foreach (var part in rig.Parts)
            {
                if (part.Kind is BodyRigKind.Arm or BodyRigKind.Hand)
                    part.Kind = BodyRigKind.None;
                else if (part.Name.StartsWith("front") || part.Kind == BodyRigKind.Tail)
                    part.Abilities = BodyRigAbility.Holds;
            }

            server.FitLimbs(SPlayer, ServerBodyRigSystem.Hash(rig), rig);
            var limbs = SEntMan.GetComponent<BodyRigLimbsComponent>(SPlayer);
            EntityUid Limb(string name) => limbs.Shows[rig.Parts.FindIndex(p => p.Name == name)];
            var left = Limb("front Left leg");
            var right = Limb("front Right leg");
            var tail = Limb("tail");
            Assert.Multiple(() =>
            {
                Assert.That(Hits(TargetBodyPart.LeftArm), Is.EquivalentTo(new[] { left, tail }));
                Assert.That(Hits(TargetBodyPart.LeftHand), Is.EquivalentTo(new[] { left, tail }));
                Assert.That(Hits(TargetBodyPart.RightArm, 1), Is.EquivalentTo(new[] { right }));
                Assert.That(Hits(TargetBodyPart.RightArm, 2), Is.EquivalentTo(new[] { tail }));
                Assert.That(Hits(TargetBodyPart.LeftLeg), Is.EquivalentTo(new[] { left, Limb("rear [bold]Left leg") }));
                Assert.That(Hits(TargetBodyPart.Groin, 1), Is.EquivalentTo(new[] { tail }));
                Assert.That(Hits(TargetBodyPart.Torso), Is.EquivalentTo(new[] { Torso }));
            });

            // Treatments and the status doll follow.
            Hurt(left, "Blunt", 40);
            Aim(TargetBodyPart.LeftArm);
            Assert.That(_targets.TryResolveTreatment(SPlayer, SPlayer, null, out var treated), Is.True);
            Assert.That(treated, Is.EqualTo(left));
            var status = SEntMan.GetComponent<TargetingComponent>(SPlayer).BodyStatus;
            Assert.That(status[TargetBodyPart.LeftArm], Is.EqualTo(status[TargetBodyPart.LeftLeg]));

            foreach (var limb in new[] { left, tail })
            {
                var at = _bodies.GetParentPartAndSlotOrNull(limb)!.Value;
                _bodies.DetachPart(at.Parent, at.Slot, limb);
            }

            Assert.Multiple(() =>
            {
                Assert.That(status[TargetBodyPart.LeftArm], Is.EqualTo(TargetIntegrity.Severed));
                Assert.That(Hits(TargetBodyPart.LeftArm), Is.EquivalentTo(new[] { Torso }));
                Assert.That(Hits(TargetBodyPart.RightArm), Is.EquivalentTo(new[] { right }));
            });
        });

        await RunTicks(5);
        await Server.WaitAssertion(() =>
        {
            // With arms, they alone are the arms; with no legs, the tail that carries the body is.
            var rig = _rig.Clone();
            foreach (var part in rig.Parts)
            {
                if (part.Kind is BodyRigKind.Leg or BodyRigKind.Foot)
                    part.Kind = BodyRigKind.None;
                else if (part.Kind == BodyRigKind.Tail)
                    part.Abilities = BodyRigAbility.Holds | BodyRigAbility.Moves;
            }

            server.FitLimbs(SPlayer, ServerBodyRigSystem.Hash(rig), rig);
            var tail = _bodies.GetBodyChildrenOfType(SPlayer, BodyPartType.Tail).Single().Id;
            var arm = _bodies.GetBodyChildrenOfType(SPlayer, BodyPartType.Arm, symmetry: BodyPartSymmetry.Left).Single().Id;
            Assert.Multiple(() =>
            {
                Assert.That(Hits(TargetBodyPart.LeftArm), Is.EquivalentTo(new[] { arm }));
                Assert.That(Hits(TargetBodyPart.LeftLeg), Is.EquivalentTo(new[] { tail }));
                Assert.That(Hits(TargetBodyPart.RightFoot), Is.EquivalentTo(new[] { tail }));
            });

            // Arms are gone with nothing in their place, and the hands left are hit where they would be.
            rig = _rig.Clone();
            foreach (var part in rig.Parts.Where(p => p.Kind == BodyRigKind.Arm))
            {
                part.Kind = BodyRigKind.None;
            }

            server.FitLimbs(SPlayer, ServerBodyRigSystem.Hash(rig), rig);
            var hand = _bodies.GetBodyChildrenOfType(SPlayer, BodyPartType.Hand, symmetry: BodyPartSymmetry.Left).Single().Id;
            Assert.That(Hits(TargetBodyPart.LeftArm), Is.EquivalentTo(new[] { hand }));
        });
    }

    /// <summary>A limb of one custom body put on another doesn't answer to the number it had there.</summary>
    [Test]
    public async Task StrayLimbsHaveNoNumber()
    {
        await Server.WaitAssertion(() =>
        {
            var at = _bodies.GetParentPartAndSlotOrNull(_first)!.Value;
            _bodies.DetachPart(at.Parent, at.Slot, _first);
            var stray = SEntMan.SpawnAttachedTo("LeftArmHuman", SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates);
            SEntMan.EnsureComponent<WGLimbComponent>(stray).Order = SEntMan.GetComponent<WGLimbComponent>(_first).Order;
            Assert.That(_bodies.TryCreatePartSlotAndAttach(Torso, "left arm 7", stray, BodyPartType.Arm), Is.True);
            Assert.That(Hits(TargetBodyPart.LeftLeg, 1), Is.EquivalentTo(new[] { Torso }));
        });
    }

    [Test]
    public async Task AnalyzerListsEveryLimb()
    {
        await Server.WaitAssertion(() =>
        {
            Hurt(_first, "Slash", 8);
            Hurt(_second, "Slash", 12);
            Hurt(_tail, "Slash", 10);

            var scan = SEntMan.System<HealthAnalyzerSystem>().BuildWoundDiagnostics(SPlayer)!;
            Assert.That(scan.Limbs, Is.Not.Null);
            Assert.Multiple(() =>
            {
                Assert.That(scan.Tailed, Is.True);
                Assert.That(scan.Parts.ContainsKey(TargetBodyPart.LeftLeg), Is.True);
                Assert.That(scan.Parts.ContainsKey(TargetBodyPart.Groin), Is.False);
                Assert.That(scan.Limbs!.Where(l => l.Zone == TargetBodyPart.LeftLeg).Select(l => (l.Limb, l.Name)),
                    Is.EqualTo(new[] { ((byte) 1, "front Left leg"), ((byte) 2, "rear boldLeft leg") }));
                Assert.That(scan.Limbs!.Single(l => l.Zone == TargetBodyPart.Groin).Name, Is.EqualTo("tail"));
                Assert.That(scan.Limbs!.All(l => l.Diagnostic.HasFindings), Is.True);
                Assert.That(scan.Missing, Is.Empty);
            });

            var at = _bodies.GetParentPartAndSlotOrNull(_tail)!.Value;
            _bodies.DetachPart(at.Parent, at.Slot, _tail);
            var lost = SEntMan.System<HealthAnalyzerSystem>().BuildWoundDiagnostics(SPlayer)!.Missing;
            Assert.That(lost.Select(l => l.Name), Is.EqualTo(new[] { "tail" }));
        });
    }

    /// <summary>The pick goes by the network event, and choosing another zone drops it.</summary>
    [Test]
    public async Task PickIsSentAndReset()
    {
        await Client.WaitPost(() => CEntMan.EntityNetManager.SendSystemNetworkMessage(
            new Content.Shared._Shitmed.Targeting.Events.TargetChangeEvent(CEntMan.GetNetEntity(CPlayer), TargetBodyPart.LeftLeg)));
        await Client.WaitPost(() => CEntMan.EntityNetManager.SendSystemNetworkMessage(new WGTargetLimbEvent(2)));
        await RunTicks(10);
        var targeting = SEntMan.GetComponent<TargetingComponent>(SPlayer);
        Assert.That((targeting.Target, targeting.Limb), Is.EqualTo((TargetBodyPart.LeftLeg, (byte) 2)));
        Assert.That(CEntMan.GetComponent<TargetingComponent>(CPlayer).Limb, Is.EqualTo(2));

        await Client.WaitPost(() => CEntMan.EntityNetManager.SendSystemNetworkMessage(new WGTargetLimbEvent(200)));
        await RunTicks(10);
        Assert.That(targeting.Limb, Is.EqualTo(2), "A number no body can have is refused.");

        await Client.WaitPost(() => CEntMan.EntityNetManager.SendSystemNetworkMessage(
            new Content.Shared._Shitmed.Targeting.Events.TargetChangeEvent(CEntMan.GetNetEntity(CPlayer), TargetBodyPart.Head)));
        await Client.WaitPost(() => CEntMan.EntityNetManager.SendSystemNetworkMessage(new WGTargetLimbEvent(1)));
        await RunTicks(10);
        Assert.That(targeting.Limb, Is.Zero, "The head holds only one.");
    }

    /// <summary>A player can only change where their own body aims, whatever body the message names.</summary>
    [Test]
    public async Task PickForAnotherBodyIsRefused()
    {
        EntityUid other = default;
        await Server.WaitPost(() => other = SEntMan.SpawnAttachedTo("MobHuman", SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates));
        await RunTicks(10);
        var own = SEntMan.GetComponent<TargetingComponent>(SPlayer).Target;
        var before = SEntMan.GetComponent<TargetingComponent>(other).Target;
        Assert.That(before, Is.Not.EqualTo(TargetBodyPart.Head));

        var netOther = SEntMan.GetNetEntity(other);
        await Client.WaitPost(() => CEntMan.EntityNetManager.SendSystemNetworkMessage(
            new Content.Shared._Shitmed.Targeting.Events.TargetChangeEvent(netOther, TargetBodyPart.Head)));
        await RunTicks(10);

        Assert.That(SEntMan.GetComponent<TargetingComponent>(other).Target, Is.EqualTo(before), "Another body's aim was changed.");
        Assert.That(SEntMan.GetComponent<TargetingComponent>(SPlayer).Target, Is.EqualTo(own));
    }
}
