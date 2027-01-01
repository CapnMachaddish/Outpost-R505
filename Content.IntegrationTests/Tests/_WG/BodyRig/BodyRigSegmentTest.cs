using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server._WG.BodyRig;
using Content.Server._WG.Wolfmed.Autodoc;
using Content.Server._WG.Wolfmed.Explosion;
using Content.Shared._Onyx.Wounds;
using Content.Shared._Shitmed.Targeting;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.Wolfmed.Autodoc;
using Content.Shared._WG.Wolfmed.Compat;
using Content.Shared._WG.Wolfmed.Targeting;
using Content.Shared.Body.Components;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Hands.Components;
using Content.Shared.Humanoid;
using Content.Shared.Inventory;
using Content.Shared.Mobs.Systems;
using Content.Shared.Rejuvenate;
using Content.Shared.Standing;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;
using ClientBodyRigSystem = Content.Client._WG.BodyRig.BodyRigSystem;
using ServerBodyRigSystem = Content.Server._WG.BodyRig.BodyRigSystem;

namespace Content.IntegrationTests.Tests._WG.BodyRig;

/// <summary>
/// A custom body's segment is a body part of its own: it is hit, hurt and cut off, the limbs drawn on it hang from it
/// and are lost with it, and the body's own limbs move to where they are drawn and back.
/// </summary>
[TestOf(typeof(ServerBodyRigSystem))]
public sealed class BodyRigSegmentTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    private ServerBodyRigSystem _server = default!;
    private SharedBodySystem _bodies = default!;
    private WoundDamageRoutingSystem _routing = default!;
    private BodyRigData _human = default!;
    private EntityUid _attacker;

    private EntityUid Torso => SEntMan.GetComponent<BodyComponent>(SPlayer).RootContainer.ContainedEntity!.Value;
    private BodyRigLimbsComponent Limbs => SEntMan.GetComponent<BodyRigLimbsComponent>(SPlayer);

    public override async Task Setup()
    {
        await base.Setup();
        _server = SEntMan.System<ServerBodyRigSystem>();
        _bodies = SEntMan.System<SharedBodySystem>();
        _routing = SEntMan.System<WoundDamageRoutingSystem>();
        var client = CEntMan.System<ClientBodyRigSystem>();
        await Client.WaitPost(() => _human = client.Template("Human", Sex.Male)!);
        Assert.That(_human, Is.Not.Null, "The client couldn't read the human art.");
        await Server.WaitPost(() => _attacker = SEntMan.SpawnAttachedTo("MobHuman", SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates));
    }

    /// <summary>A segment, as the body's last part, drawn on another.</summary>
    private static int AddSegment(BodyRigData rig, int parent)
    {
        rig.Parts.Add(new BodyRigPart
        {
            Name = $"segment {rig.Parts.Count}",
            Kind = BodyRigKind.Segment,
            Parent = parent,
            Pixels = (byte[]) rig.Parts[0].Pixels.Clone(),
        });

        return rig.Parts.Count - 1;
    }

    private static List<int> Of(BodyRigData rig, BodyRigKind kind)
    {
        return Enumerable.Range(0, rig.Parts.Count).Where(i => rig.Parts[i].Kind == kind).ToList();
    }

    /// <summary>The human with its legs on a segment and a second pair, with feet, on another that hangs from it.</summary>
    private BodyRigData LongBody(out int front, out int rear)
    {
        var rig = _human.Clone();
        var legs = Of(rig, BodyRigKind.Leg);
        var feet = Of(rig, BodyRigKind.Foot);
        front = AddSegment(rig, 0);
        rear = AddSegment(rig, front);
        foreach (var leg in legs)
        {
            rig.Parts[leg].Parent = front;
            var hind = rig.Parts[leg].Clone();
            hind.Name = $"hind {hind.Side}";
            hind.Parent = rear;
            rig.Parts.Add(hind);
            var foot = rig.Parts[feet.First(f => rig.Parts[f].Parent == leg)].Clone();
            foot.Parent = rig.Parts.Count - 1;
            rig.Parts.Add(foot);
        }

        Assert.That(BodyRigRules.Validate(rig, BodyRigRules.Limits.Default), Is.Null);
        return rig;
    }

    private void Fit(BodyRigData rig)
    {
        var humanoid = SEntMan.GetComponent<HumanoidAppearanceComponent>(SPlayer);
        humanoid.BodyRig = ServerBodyRigSystem.Hash(rig);
        _server.FitLimbs(SPlayer, humanoid.BodyRig, rig);
        AssertFitted(rig);
    }

    /// <summary>Every limb stands for its part, hangs from what that is drawn on, and shares no slot with another.</summary>
    private void AssertFitted(BodyRigData rig)
    {
        var shows = Limbs.Shows;
        var children = _bodies.GetBodyChildren(SPlayer).ToList();
        Assert.Multiple(() =>
        {
            Assert.That(children.Select(c => c.Id), Is.EquivalentTo(shows.Values));
            Assert.That(SEntMan.GetComponent<BodyComponent>(SPlayer).LegEntities,
                Is.EquivalentTo(shows.Where(s => BodyRigRules.Can(rig.Parts[s.Key], BodyRigAbility.Moves)).Select(s => s.Value)));
            Assert.That(Limbs.Parts, Has.Count.EqualTo(shows.Count));
            Assert.That(children.Select(c => _bodies.GetParentPartAndSlotOrNull(c.Id)?.Slot), Is.Unique);
            Assert.That(SEntMan.GetComponent<HumanoidAppearanceComponent>(SPlayer).BodyRigPresent, Is.EqualTo(ulong.MaxValue));
            for (var i = 0; i < rig.Parts.Count; i++)
            {
                var part = rig.Parts[i];
                if (part.Kind is BodyRigKind.None or BodyRigKind.Torso or BodyRigKind.Head)
                    continue;

                var on = part.Parent;
                while (on >= 0 && rig.Parts[on].Kind == BodyRigKind.None)
                {
                    on = rig.Parts[on].Parent;
                }

                Assert.That(shows.ContainsKey(i), Is.True, $"{part.Name} is no body part.");
                Assert.That(_bodies.GetParentPartOrNull(shows[i]), Is.EqualTo(on < 0 ? Torso : shows[on]), $"{part.Name} hangs from the wrong part.");
            }
        });
    }

    private bool Hurt(EntityUid part, string type, float amount)
    {
        var damage = new DamageSpecifier(Server.ResolveDependency<IPrototypeManager>().Index<DamageTypePrototype>(type), amount);
        // Damage nobody deals is held under the part's cap, and cuts nothing off.
        return _routing.TryApplyPartDamage(SPlayer, part, damage, _attacker, ignoreResistances: true);
    }

    /// <summary>Blasts a body until there is nothing left to take.</summary>
    private void Blast(EntityUid body)
    {
        var explosions = SEntMan.System<WolfmedExplosionSystem>();
        var blast = new DamageSpecifier(Server.ResolveDependency<IPrototypeManager>().Index<DamageTypePrototype>("Blunt"), 1000);
        explosions.ForcedRoll = 0f;
        try
        {
            for (var i = 0; i < 40; i++)
            {
                explosions.TryBlastDismember(body, blast);
            }
        }
        finally
        {
            explosions.ForcedRoll = null;
        }
    }

    /// <summary>Cuts at a part until it comes off, up to more than any limb stands. One at its cap takes no more damage, but comes off.</summary>
    private bool CutOff(EntityUid part)
    {
        for (var i = 0; i < 20 && _bodies.GetParentPartOrNull(part) != null; i++)
        {
            Hurt(part, "Slash", 30);
        }

        return _bodies.GetParentPartOrNull(part) == null;
    }

    [Test]
    public async Task LimbsHangFromWhatTheyAreDrawnOn()
    {
        await Server.WaitAssertion(() =>
        {
            var body = SEntMan.GetComponent<BodyComponent>(SPlayer);
            var leg = _bodies.GetBodyChildrenOfType(SPlayer, BodyPartType.Leg, symmetry: BodyPartSymmetry.Left).Single().Id;
            var organs = _bodies.GetBodyOrgans(SPlayer).Select(o => o.Id).ToList();
            var rig = LongBody(out var front, out var rear);
            Fit(rig);

            Assert.Multiple(() =>
            {
                Assert.That(SEntMan.Deleted(leg), Is.False, "The species' own leg should move, not be replaced.");
                Assert.That(_bodies.GetParentPartOrNull(leg), Is.EqualTo(Limbs.Shows[front]));
                Assert.That(_bodies.GetPartOrgans(Limbs.Shows[front]), Is.Empty);
                Assert.That(_bodies.GetPartOrgans(Limbs.Shows[rear]), Is.Empty);
                Assert.That(_bodies.GetBodyOrgans(SPlayer).Select(o => o.Id), Is.EquivalentTo(organs));
                Assert.That(body.LegEntities, Has.Count.EqualTo(4));
                Assert.That(body.RequiredLegs, Is.EqualTo(4));
                Assert.That(SEntMan.GetComponent<MetaDataComponent>(Limbs.Shows[front]).EntityName, Is.EqualTo(rig.Parts[front].Name));
            });

            // The same again changes nothing, and so does going by another body, for what both have.
            var before = Limbs.Parts.ToDictionary(p => p.Key, p => p.Value);
            Fit(rig);
            Assert.That(Limbs.Parts, Is.EquivalentTo(before));

            Fit(_human.Clone());
            Assert.Multiple(() =>
            {
                Assert.That(_bodies.GetBodyChildrenOfType(SPlayer, BodyPartType.Segment), Is.Empty);
                Assert.That(body.LegEntities, Has.Count.EqualTo(2));
                Assert.That(SEntMan.GetComponent<HandsComponent>(SPlayer).Count, Is.EqualTo(2));
            });

            Fit(rig);

            // Anything can hang from anything: the legs' order is turned round, and an arm goes on a segment.
            var turned = rig.Clone();
            turned.Parts[rear].Parent = 0;
            turned.Parts[front].Parent = rear;
            turned.Parts[Of(turned, BodyRigKind.Arm)[0]].Parent = rear;
            Fit(turned);
            Assert.Multiple(() =>
            {
                Assert.That(body.LegEntities, Has.Count.EqualTo(4));
                Assert.That(SEntMan.GetComponent<HandsComponent>(SPlayer).Count, Is.EqualTo(2));
            });

            // Through decoration too, and a hand on a segment itself.
            var odd = rig.Clone();
            odd.Parts[front].Kind = BodyRigKind.None;
            odd.Parts[Of(odd, BodyRigKind.Hand)[0]].Parent = rear;
            Fit(odd);
            Assert.That(SEntMan.GetComponent<HandsComponent>(SPlayer).Count, Is.EqualTo(2));
        });

        await RunSeconds(2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.System<StandingStateSystem>().IsDown(SPlayer), Is.False);
            Assert.That(SEntMan.System<MobStateSystem>().IsAlive(SPlayer), Is.True);
        });
    }

    [Test]
    public async Task SegmentIsHitAndHurt()
    {
        await Server.WaitAssertion(() =>
        {
            Fit(LongBody(out var front, out var rear));
            var targets = SEntMan.System<WoundTargetResolver>();
            var (a, b) = (Limbs.Shows[front], Limbs.Shows[rear]);
            Assert.That(targets.GetLimbs(SPlayer, TargetBodyPart.Groin), Is.EqualTo(new[] { a, b, Torso }));
            Assert.That(targets.TryResolve(SPlayer, TargetBodyPart.Groin, null, out var hit, 2), Is.True);
            Assert.That(hit, Is.EqualTo(b));

            // The map has no air, which may have hurt it already.
            var torso = SEntMan.GetComponent<DamageableComponent>(Torso).TotalDamage.Float();
            Assert.That(Hurt(b, "Slash", 40), Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(SEntMan.GetComponent<DamageableComponent>(b).TotalDamage.Float(), Is.GreaterThan(0f));
                Assert.That(SEntMan.GetComponent<DamageableComponent>(a).TotalDamage.Float(), Is.Zero);
                Assert.That(SEntMan.GetComponent<DamageableComponent>(Torso).TotalDamage.Float(), Is.EqualTo(torso));
            });
        });

        await RunSeconds(2);
        await Server.WaitAssertion(() =>
        {
            var segment = Limbs.Body!.Parts.FindLastIndex(p => p.Kind == BodyRigKind.Segment);
            Assert.That(SEntMan.GetComponent<BodyRigWoundsComponent>(SPlayer).Tiers[segment * 2], Is.GreaterThan(0), "Its wounds don't show on it.");
        });
    }

    [Test]
    public async Task LosingASegmentTakesWhatHangsFromIt()
    {
        var standing = SEntMan.System<StandingStateSystem>();
        BodyRigData rig = default!;
        await Server.WaitAssertion(() =>
        {
            rig = LongBody(out var front, out var rear);
            Fit(rig);
            var body = SEntMan.GetComponent<BodyComponent>(SPlayer);
            var humanoid = SEntMan.GetComponent<HumanoidAppearanceComponent>(SPlayer);

            Assert.That(CutOff(Limbs.Shows[rear]), Is.True, "A segment can't be cut off.");
            var left = _bodies.GetBodyChildren(SPlayer).Select(c => c.Id).ToHashSet();
            Assert.Multiple(() =>
            {
                Assert.That(body.LegEntities, Has.Count.EqualTo(2), "The legs on the segment should go with it.");
                Assert.That(left, Does.Contain(Limbs.Shows[front]));
                foreach (var (part, limb) in Limbs.Shows)
                {
                    var gone = (BodyRigRules.Chain(rig, part) & 1UL << rear) != 0;
                    Assert.That(left.Contains(limb), Is.Not.EqualTo(gone), rig.Parts[part].Name);
                    Assert.That((humanoid.BodyRigPresent & 1UL << part) == 0, Is.EqualTo(gone), $"{rig.Parts[part].Name} shows wrongly.");
                }
            });
        });

        await RunSeconds(2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(standing.IsDown(SPlayer), Is.False, "It still has its front legs.");
            var front = Limbs.Body!.Parts.FindIndex(p => p.Kind == BodyRigKind.Segment);
            Assert.That(CutOff(Limbs.Shows[front]), Is.True);
            Assert.That(SEntMan.GetComponent<BodyComponent>(SPlayer).LegEntities, Is.Empty);
            Assert.That(standing.IsDown(SPlayer), Is.True);

            // Rejuvenation gives the custom body's limbs back.
            SEntMan.EventBus.RaiseLocalEvent(SPlayer, new RejuvenateEvent());
            AssertFitted(rig);
            Assert.That(SEntMan.GetComponent<BodyComponent>(SPlayer).LegEntities, Has.Count.EqualTo(4));
        });

        await RunSeconds(2);
        await Server.WaitAssertion(() => AssertFitted(rig));
    }

    /// <summary>A segment the head is drawn on is hurt like any, but isn't cut off from under it.</summary>
    [Test]
    public async Task WhatTheHeadIsDrawnOnStays()
    {
        await Server.WaitAssertion(() =>
        {
            var rig = _human.Clone();
            var neck = AddSegment(rig, 0);
            rig.Parts[rig.Parts.FindIndex(p => p.Kind == BodyRigKind.Head)].Parent = neck;
            Fit(rig);
            Assert.That(CutOff(Limbs.Shows[neck]), Is.False);
            Assert.That(SEntMan.GetComponent<DamageableComponent>(Limbs.Shows[neck]).TotalDamage.Float(), Is.GreaterThan(0f));
            Assert.That(_bodies.GetBodyChildrenOfType(SPlayer, BodyPartType.Head).Count(), Is.EqualTo(1));

            var arm = Limbs.Shows[Of(rig, BodyRigKind.Arm)[0]];
            var surgery = SEntMan.System<Content.Server._Shitmed.Medical.Surgery.SurgerySystem>();
            _server.Update(1f);
            Assert.That(surgery.WolfmedSurgeryValid(SPlayer, Limbs.Shows[neck], "SurgeryRemovePart"), Is.False, "Surgeons don't cut it off either.");
            Assert.That(surgery.WolfmedSurgeryValid(SPlayer, arm, "SurgeryRemovePart"), Is.True);
            Assert.That(CutOff(arm), Is.True, "Other limbs are still lost.");
        });
    }

    /// <summary>What the torso is drawn on isn't torn off either, with the limbs on it; those are taken in its stead.</summary>
    [Test]
    public async Task WhatTheTorsoIsDrawnOnStays()
    {
        await Server.WaitAssertion(() =>
        {
            var rig = LongBody(out var front, out var rear);
            rig.Parts[front].Parent = -1;
            rig.Parts[rig.Parts.FindIndex(p => p.Kind == BodyRigKind.Torso)].Parent = front;
            Assert.That(BodyRigRules.Validate(rig.Clone(), BodyRigRules.Limits.Default), Is.Null);
            Fit(rig);
            var barrel = Limbs.Shows[front];
            var loose = Limbs.Shows[rear];
            var bodies = SEntMan.System<WolfmedBodySystem>();
            var amputation = SEntMan.System<AmputationSystem>();
            Assert.That(bodies.MayDetach(barrel), Is.False);
            Assert.That(bodies.TryDetachPart(barrel), Is.False);
            Assert.That(amputation.TryAmputate(SPlayer, barrel), Is.False);
            Assert.That(bodies.MayDetach(loose), Is.True);

            Blast(SPlayer);

            var left = _bodies.GetBodyChildren(SPlayer).Select(part => part.Id).ToList();
            Assert.That(left, Does.Contain(barrel));
            Assert.That(left, Does.Not.Contain(loose));
            Assert.That(left.Select(part => SEntMan.GetComponent<BodyPartComponent>(part).PartType),
                Is.EquivalentTo(new[] { BodyPartType.Torso, BodyPartType.Head, BodyPartType.Segment }));
        });
    }

    /// <summary>A body saved with its torso on a limb, as was once allowed, is worn but the limb is lost like any.</summary>
    [TestCase(BodyRigKind.Arm, BodyRigAbility.None, true)]
    [TestCase(BodyRigKind.Segment, BodyRigAbility.Holds, true)]
    [TestCase(BodyRigKind.Segment, BodyRigAbility.None, false)]
    public async Task LimbsUnderTheTorsoAreLost(BodyRigKind kind, BodyRigAbility abilities, bool lost)
    {
        await Server.WaitAssertion(() =>
        {
            var rig = _human.Clone();
            var under = AddSegment(rig, -1);
            rig.Parts[under].Kind = kind;
            rig.Parts[under].Side = BodyRigSide.Left;
            rig.Parts[under].Abilities = abilities;
            rig.Parts[rig.Parts.FindIndex(p => p.Kind == BodyRigKind.Torso)].Parent = under;
            Fit(rig);
            Assert.That(SEntMan.System<WolfmedBodySystem>().MayDetach(Limbs.Shows[under]), Is.EqualTo(lost));
            Assert.That(CutOff(Limbs.Shows[under]), Is.EqualTo(lost));
            var present = SEntMan.GetComponent<HumanoidAppearanceComponent>(SPlayer).BodyRigPresent;
            Assert.That(present & 1UL << rig.Parts.FindIndex(p => p.Kind == BodyRigKind.Torso), Is.Not.Zero, "The torso is still drawn.");
        });
    }

    /// <summary>Armour that keeps limbs on through blasts does so on every body, whichever roll the blast takes them by.</summary>
    [Test]
    public async Task BlastLinersKeepLimbsOn([Values] bool lined)
    {
        await Server.WaitAssertion(() =>
        {
            var at = SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates;
            var suit = SEntMan.SpawnAttachedTo(lined ? "ClothingOuterHardsuitMaxim" : "ClothingOuterHardsuitEngineering", at);
            var inventory = SEntMan.System<InventorySystem>();
            Assert.That(inventory.TryEquip(_attacker, suit, "outerClothing", silent: true, force: true), Is.True);

            var arms = _bodies.GetBodyChildrenOfType(_attacker, BodyPartType.Arm).Count();
            Blast(_attacker);

            Assert.That(_bodies.GetBodyChildrenOfType(_attacker, BodyPartType.Arm).Count(), lined ? Is.EqualTo(arms) : Is.Zero);
        });
    }

    /// <summary>An autodoc treats tails and segments as it does any limb.</summary>
    [Test]
    public async Task AutodocsTreatThem()
    {
        await Server.WaitAssertion(() =>
        {
            var rig = LongBody(out var front, out _);
            rig.Parts.Add(new BodyRigPart { Name = "tail", Kind = BodyRigKind.Tail, Parent = 0, Pixels = (byte[]) rig.Parts[0].Pixels.Clone() });
            Fit(rig);
            var uid = SEntMan.SpawnAttachedTo("WolfmedTestAutodoc", SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates);
            var pod = new Entity<AutodocComponent>(uid, SEntMan.GetComponent<AutodocComponent>(uid));
            var autodoc = SEntMan.System<AutodocSystem>();
            Assert.That(autodoc.TryInsert(pod, SPlayer), Is.True);
            var listed = autodoc.GetAvailable(pod, SPlayer).Select(entry => entry.Part).ToHashSet();
            var zones = SEntMan.System<WoundTargetResolver>();
            foreach (var part in new[] { front, rig.Parts.Count - 1 })
            {
                var zone = zones.GetZone(SEntMan.GetComponent<BodyPartComponent>(Limbs.Shows[part]));
                Assert.That(zone, Is.Not.Null);
                Assert.That(listed, Does.Contain(zone!.Value));
            }

            SEntMan.DeleteEntity(uid);
        });
    }

    /// <summary>A segment can hold items and carry the body, as any limb can.</summary>
    [Test]
    public async Task SegmentCanHoldAndMove()
    {
        await Server.WaitAssertion(() =>
        {
            var rig = _human.Clone();
            rig.Parts.RemoveRange(4, 4);
            var segment = AddSegment(rig, 0);
            rig.Parts[segment].Abilities = BodyRigAbility.Holds | BodyRigAbility.Moves;
            Fit(rig);
            var body = SEntMan.GetComponent<BodyComponent>(SPlayer);
            Assert.Multiple(() =>
            {
                Assert.That(body.LegEntities, Is.EquivalentTo(new[] { Limbs.Shows[segment] }));
                Assert.That(SEntMan.GetComponent<HandsComponent>(SPlayer).Count, Is.EqualTo(3));
                Assert.That(SEntMan.System<StandingStateSystem>().IsDown(SPlayer), Is.False);
            });

            Assert.That(CutOff(Limbs.Shows[segment]), Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(body.LegEntities, Is.Empty);
                Assert.That(SEntMan.GetComponent<HandsComponent>(SPlayer).Count, Is.EqualTo(2));
                Assert.That(SEntMan.System<StandingStateSystem>().IsDown(SPlayer), Is.True);
            });
        });
    }
}
