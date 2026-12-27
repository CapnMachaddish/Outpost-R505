using System.Collections.Generic;
using System.Linq;
using Content.Client._WG.CharacterStudio;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server._Shitmed.Medical.Surgery;
using Content.Server._WG.BodyRig;
using Content.Server._WG.Synthetics;
using Content.Server.Administration.Systems;
using Content.Shared._Onyx.Wounds;
using Content.Shared._Shitmed.Body.Events;
using Content.Shared._Shitmed.Medical.Surgery.Steps.Parts;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.LimbTargeting;
using Content.Shared.Body.Components;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Humanoid;
using Content.Shared.Rejuvenate;
using Content.Shared.Standing;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;
using ClientBodyRigSystem = Content.Client._WG.BodyRig.BodyRigSystem;
using ServerBodyRigSystem = Content.Server._WG.BodyRig.BodyRigSystem;

namespace Content.IntegrationTests.Tests._WG.BodyRig;

/// <summary>The reattach surgery puts back any limb a custom body lost, on the part it hangs from and nowhere else.</summary>
[TestOf(typeof(BodyRigSurgerySystem))]
public sealed class BodyRigReattachTest : InteractionTest
{
    private static readonly EntProtoId Reattach = "WGSurgeryReattachLimb";
    private static readonly EntProtoId TreatStump = "WGSurgeryHealAmputationConsequence";
    private static readonly EntProtoId AttachLeftArm = "SurgeryAttachLeftArm";
    private static readonly EntProtoId AttachLeftLeg = "SurgeryAttachLeftLeg";
    private static readonly EntProtoId LeftArm = "LeftArmHuman";
    private static readonly EntProtoId CyberArm = "JawsOfLifeLeftArm";
    private static readonly EntProtoId Tool = "OmnimedTool";
    private static readonly ProtoId<DamageTypePrototype> Slash = "Slash";

    protected override string PlayerPrototype => "MobHuman";

    private ServerBodyRigSystem _server = default!;
    private SharedBodySystem _bodies = default!;
    private SurgerySystem _surgery = default!;
    private WoundDamageRoutingSystem _routing = default!;
    private SharedHandsSystem _hands = default!;
    private BodyRigData _human = default!;
    private EntityUid _surgeon;
    private EntityUid _tool;

    private EntityUid Torso => SEntMan.GetComponent<BodyComponent>(SPlayer).RootContainer.ContainedEntity!.Value;
    private BodyRigLimbsComponent Limbs => SEntMan.GetComponent<BodyRigLimbsComponent>(SPlayer);
    private BodyComponent Body => SEntMan.GetComponent<BodyComponent>(SPlayer);
    private HumanoidAppearanceComponent Humanoid => SEntMan.GetComponent<HumanoidAppearanceComponent>(SPlayer);

    public override async Task Setup()
    {
        await base.Setup();
        _server = SEntMan.System<ServerBodyRigSystem>();
        _bodies = SEntMan.System<SharedBodySystem>();
        _surgery = SEntMan.System<SurgerySystem>();
        _routing = SEntMan.System<WoundDamageRoutingSystem>();
        _hands = SEntMan.System<SharedHandsSystem>();
        await Client.WaitPost(() => _human = CEntMan.System<ClientBodyRigSystem>().Template("Human", Sex.Male)!);
        await Server.WaitPost(() =>
        {
            var at = SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates;
            _surgeon = SEntMan.SpawnAttachedTo("MobHuman", at);
            _tool = SEntMan.SpawnAttachedTo(Tool, at);
            Assert.That(_hands.TryPickupAnyHand(_surgeon, _tool, checkActionBlocker: false), Is.True);
        });
    }

    private static int Find(BodyRigData rig, BodyRigKind kind, BodyRigSide side, int skip = 0)
    {
        return Enumerable.Range(0, rig.Parts.Count).Where(i => rig.Parts[i].Kind == kind && rig.Parts[i].Side == side).Skip(skip).First();
    }

    /// <summary>The human with a second pair of legs on one segment after another, a holding tail and a second left arm.</summary>
    private BodyRigData Much()
    {
        var rig = StudioDocument.Copy(_human);
        var tail = StudioBody.Add(rig, 0, "Tail");
        Paint(rig, tail, BodyRigKind.Tail);
        StudioBody.SetAbility(rig, tail, BodyRigAbility.Holds, true);
        var front = StudioBody.Add(rig, 0, "Front");
        Paint(rig, front, BodyRigKind.Segment);
        var rear = StudioBody.Add(rig, Index(rig, "Front"), "Rear");
        Paint(rig, rear, BodyRigKind.Segment);
        StudioBody.Duplicate(rig, Find(rig, BodyRigKind.Arm, BodyRigSide.Left), n => $"Extra {n}");
        foreach (var side in new[] { BodyRigSide.Left, BodyRigSide.Right })
        {
            StudioBody.Duplicate(rig, Find(rig, BodyRigKind.Leg, side), n => $"Hind {n}");
        }

        foreach (var part in rig.Parts.Where(p => p.Kind == BodyRigKind.Leg))
        {
            part.Parent = Index(rig, part.Name.StartsWith("Hind") ? "Rear" : "Front");
        }

        Assert.That(BodyRigRules.Validate(rig, BodyRigRules.Limits.Default), Is.Null);
        return rig;
    }

    private static int Index(BodyRigData rig, string name)
    {
        return rig.Parts.FindIndex(p => p.Name == name);
    }

    private static void Paint(BodyRigData rig, int part, BodyRigKind kind)
    {
        rig.Parts[part].Pixels = (byte[]) rig.Parts[0].Pixels.Clone();
        StudioBody.SetKind(rig, part, kind);
    }

    private BodyRigData Fit(BodyRigData rig)
    {
        Humanoid.BodyRig = ServerBodyRigSystem.Hash(rig);
        _server.FitLimbs(SPlayer, Humanoid.BodyRig, rig);
        SEntMan.System<StandingStateSystem>().Down(SPlayer);
        return rig;
    }

    private bool Valid(EntProtoId surgery, EntityUid part)
    {
        return _surgery.WolfmedSurgeryValid(SPlayer, part, surgery);
    }

    private bool Attached(EntityUid limb)
    {
        return _bodies.BodyHasChild(SPlayer, limb);
    }

    private void CutOff(EntityUid part)
    {
        var slash = new DamageSpecifier(Server.ResolveDependency<IPrototypeManager>().Index(Slash), 30);
        for (var i = 0; i < 20 && _bodies.GetParentPartOrNull(part) != null; i++)
        {
            _routing.TryApplyPartDamage(SPlayer, part, slash, _surgeon, ignoreResistances: true);
        }

        Assert.That(Attached(part), Is.False);
    }

    /// <summary>Carries out a surgery as the surgeon would, step by step, with a limb in the other hand. Whether it got done.</summary>
    private bool Operate(EntProtoId surgery, EntityUid part, EntityUid? limb = null)
    {
        var held = limb is { } other && _hands.TryPickupAnyHand(_surgeon, other, checkActionBlocker: false);
        Assert.That(held, Is.EqualTo(limb != null), "The surgeon can't hold the limb.");
        var ent = _surgery.GetSingleton(surgery)!.Value;
        var done = false;
        for (var i = 0; i < 10 && Valid(surgery, part) && _surgery.GetNextStep(SPlayer, part, ent) is { } next; i++)
        {
            var of = SEntMan.GetComponent<MetaDataComponent>(next.Surgery).EntityPrototype!.ID;
            if (!_surgery.WolfmedPerformStep(_surgeon, SPlayer, part, of, next.Surgery.Comp.Steps[next.Step], true))
                break;

            done = of == surgery.Id && next.Step == next.Surgery.Comp.Steps.Count - 1;
            if (done)
                break;
        }

        foreach (var item in _hands.EnumerateHeld(_surgeon).Where(item => item != _tool).ToList())
        {
            _hands.TryDrop(_surgeon, item, checkActionBlocker: false);
        }

        return done;
    }

    private void PutBack(EntityUid on, EntityUid limb)
    {
        if (Valid(TreatStump, on))
            Assert.That(Operate(TreatStump, on), Is.True, "The stump can't be treated.");

        // A limb as hurt as one that was just cut off wouldn't work until it is healed, as any.
        SEntMan.System<DamageableSystem>().SetAllDamage(limb, SEntMan.GetComponent<DamageableComponent>(limb), 0);
        Assert.That(Operate(Reattach, on, limb), Is.True, $"{SEntMan.ToPrettyString(limb)} can't be put back.");
        Assert.That(_bodies.GetParentPartOrNull(limb), Is.EqualTo(on));
        Assert.That(SEntMan.GetComponent<BodyPartComponent>(limb).Enabled, Is.True);
    }

    [Test]
    public async Task EveryLimbGoesBackWhereItWas()
    {
        var slots = new Dictionary<EntityUid, string>();
        var shows = new Dictionary<int, EntityUid>();
        BodyRigData rig = default!;
        await Server.WaitAssertion(() =>
        {
            rig = Fit(Much());
            shows = new Dictionary<int, EntityUid>(Limbs.Shows);
            Assert.That(SEntMan.GetComponent<HandsComponent>(SPlayer).Count, Is.EqualTo(4));
            foreach (var limb in shows.Values)
            {
                slots[limb] = _bodies.GetParentPartAndSlotOrNull(limb)?.Slot ?? "";
                Assert.That(Valid(Reattach, limb), Is.False, "There is nothing to put back yet.");
            }

            // With one left leg gone but another there, and then with all of them gone along with what they hang from.
            var leg = shows[Find(rig, BodyRigKind.Leg, BodyRigSide.Left)];
            var front = shows[Index(rig, "Front")];
            var on = _bodies.GetParentPartOrNull(leg)!.Value;
            CutOff(leg);
            Assert.That(Valid(Reattach, on), Is.False, "The stump has to be treated first.");
            PutBack(on, leg);

            CutOff(front);
            Assert.Multiple(() =>
            {
                Assert.That(Body.LegEntities, Is.Empty);
                Assert.That(SEntMan.HasComponent<BodyRigSocketsComponent>(front), Is.False);
                Assert.That(Valid(AttachLeftLeg, Torso), Is.False, "The legs don't hang from the torso any more.");
            });

            var parts = rig.Parts.Select((_, i) => i).Where(i => shows.ContainsKey(i) && !Attached(shows[i]))
                .OrderBy(i => System.Numerics.BitOperations.PopCount(BodyRigRules.Chain(rig, i))).ToList();
            Assert.That(parts, Has.Count.EqualTo(2 + 4 + 4));
            foreach (var part in parts)
            {
                PutBack(shows[Limbs.Places[part].On], shows[part]);
            }

            var tail = shows[Index(rig, "Tail")];
            _bodies.DetachPart(Torso, slots[tail], tail);
            Assert.That(SEntMan.GetComponent<HandsComponent>(SPlayer).Count, Is.EqualTo(3));
            PutBack(Torso, tail);

            Assert.Multiple(() =>
            {
                Assert.That(Limbs.Shows, Is.EquivalentTo(shows));
                Assert.That(Humanoid.BodyRigPresent, Is.EqualTo(ulong.MaxValue));
                Assert.That(Body.LegEntities, Has.Count.EqualTo(4));
                Assert.That(SEntMan.GetComponent<HandsComponent>(SPlayer).Count, Is.EqualTo(4));
                foreach (var (limb, slot) in slots)
                {
                    Assert.That(_bodies.GetParentPartAndSlotOrNull(limb)?.Slot ?? "", Is.EqualTo(slot));
                    Assert.That(Valid(Reattach, limb), Is.False);
                }
            });
        });

        await RunTicks(10);
        await Client.WaitAssertion(() =>
        {
            var torso = CEntMan.GetEntity(SEntMan.GetNetEntity(Torso));
            Assert.That(CEntMan.GetComponent<BodyRigSocketsComponent>(torso).Open, Is.Empty);
        });
    }

    /// <summary>A limb is still itself once those before it are lost and the body is fitted again.</summary>
    [Test]
    public async Task LimbsKeepTheirPlaces()
    {
        await Server.WaitAssertion(() =>
        {
            var rig = Fit(Much());
            var firstPart = Find(rig, BodyRigKind.Arm, BodyRigSide.Left);
            var part = Find(rig, BodyRigKind.Arm, BodyRigSide.Left, 1);
            var second = Limbs.Shows[part];
            CutOff(Limbs.Shows[firstPart]);
            SEntMan.EventBus.RaiseLocalEvent(SPlayer, new RejuvenateEvent());
            Assert.Multiple(() =>
            {
                Assert.That(Limbs.Shows[part], Is.EqualTo(second));
                Assert.That(Limbs.Shows[firstPart], Is.Not.EqualTo(second));
                Assert.That(SEntMan.GetComponent<MetaDataComponent>(second).EntityName, Is.EqualTo(rig.Parts[part].Name));
                Assert.That(SEntMan.GetComponent<HandsComponent>(SPlayer).Count, Is.EqualTo(4));
                Assert.That(Humanoid.BodyRigPresent, Is.EqualTo(ulong.MaxValue));
            });
        });
    }

    /// <summary>A heal by staff between putting a limb on and sealing it closes the surgery, so it switches the limb on itself.</summary>
    [Test]
    public async Task AStaffHealFinishesAHalfDoneReattach()
    {
        await Server.WaitAssertion(() =>
        {
            var rig = Fit(Much());
            var arm = Limbs.Shows[Find(rig, BodyRigKind.Arm, BodyRigSide.Left, 1)];
            var off = new BodyPartEnableChangedEvent(false);
            SEntMan.EventBus.RaiseLocalEvent(arm, ref off);
            SEntMan.EnsureComponent<BodyPartReattachedComponent>(arm);
            Assert.That(SEntMan.GetComponent<BodyPartComponent>(arm).Enabled, Is.False, "Precondition: the limb waits for its seal.");

            SEntMan.System<RejuvenateSystem>().PerformRejuvenate(SPlayer);
            Assert.Multiple(() =>
            {
                Assert.That(SEntMan.HasComponent<BodyPartReattachedComponent>(arm), Is.False);
                Assert.That(SEntMan.GetComponent<BodyPartComponent>(arm).Enabled, Is.True);
                Assert.That(SEntMan.GetComponent<HandsComponent>(SPlayer).Count, Is.EqualTo(4));
            });
        });
    }

    [Test]
    public async Task AnotherLimbTakesItsPlace()
    {
        await Server.WaitAssertion(() =>
        {
            var rig = Fit(Much());
            var part = Find(rig, BodyRigKind.Arm, BodyRigSide.Left, 1);
            var arm = Limbs.Shows[part];
            var hand = Limbs.Shows[rig.Parts.FindIndex(p => p.Parent == part)];
            var first = Limbs.Shows[Find(rig, BodyRigKind.Arm, BodyRigSide.Left)];
            CutOff(arm);
            Assert.That(SEntMan.GetComponent<HandsComponent>(SPlayer).Count, Is.EqualTo(3));

            var other = SEntMan.SpawnAttachedTo(LeftArm, SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates);
            PutBack(Torso, other);
            Assert.Multiple(() =>
            {
                Assert.That(Limbs.Shows[part], Is.EqualTo(other));
                Assert.That(Limbs.Parts.ContainsKey(arm), Is.False);
                Assert.That(SEntMan.GetComponent<MetaDataComponent>(other).EntityName, Is.EqualTo(rig.Parts[part].Name));
                Assert.That(Humanoid.BodyRigPresent & 1UL << part, Is.Not.Zero, "It isn't drawn.");
                Assert.That(Attached(first), Is.True);
            });

            PutBack(other, hand);
            Assert.That(SEntMan.GetComponent<HandsComponent>(SPlayer).Count, Is.EqualTo(4));

            // Rejuvenation still gives back all that is missing.
            CutOff(other);
            SEntMan.EventBus.RaiseLocalEvent(SPlayer, new RejuvenateEvent());
            Assert.That(SEntMan.GetComponent<HandsComponent>(SPlayer).Count, Is.EqualTo(4));
        });
    }

    /// <summary>The surgery and its refusal say which limbs are missing, by name and by what would do.</summary>
    [Test]
    public async Task MissingLimbsAreNamed()
    {
        await Server.WaitAssertion(() =>
        {
            var rig = Fit(Much());
            var surgeries = SEntMan.System<BodyRigSurgerySystem>();
            var surgery = _surgery.GetSingleton(Reattach)!.Value;
            Assert.That(surgeries.SurgeryName(surgery, Torso, "Reattach"), Is.EqualTo("Reattach"));

            var part = Find(rig, BodyRigKind.Leg, BodyRigSide.Left, 1);
            var rear = Limbs.Shows[Index(rig, "Rear")];
            CutOff(Limbs.Shows[part]);
            CutOff(Limbs.Shows[Index(rig, "Tail")]);
            Assert.Multiple(() =>
            {
                Assert.That(surgeries.SurgeryName(surgery, rear, "Reattach"), Is.EqualTo($"Reattach: {rig.Parts[part].Name} (left leg)"));
                Assert.That(surgeries.SurgeryName(surgery, Torso, "Reattach"), Is.EqualTo("Reattach: Tail"), "A name that says it all stands alone.");
                Assert.That(surgeries.SurgeryName(_surgery.GetSingleton(TreatStump)!.Value, rear, "Treat"), Is.EqualTo("Treat"));
                Assert.That(surgeries.Misfit(SEntMan.GetComponent<BodyRigSocketsComponent>(rear).Open),
                    Is.EqualTo($"This limb does not fit. The patient needs: {rig.Parts[part].Name} (left leg)."));
            });
        });
    }

    /// <summary>Tails and segments the fabricators make stand for lost ones, and the limbs on a lost segment go on the new one.</summary>
    [TestCase("WGBioSynthTail", "WGBioSynthSegment")]
    [TestCase("WGBodyRigTailIPC", "WGBodyRigSegmentIPC")]
    public async Task MadeLimbsFit(string tail, string segment)
    {
        await Server.WaitAssertion(() =>
        {
            var rig = Fit(Much());
            var at = SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates;
            var index = Index(rig, "Rear");
            var leg = Find(rig, BodyRigKind.Leg, BodyRigSide.Left, 1);
            var lost = Limbs.Shows[leg];
            var front = Limbs.Shows[Index(rig, "Front")];
            CutOff(Limbs.Shows[Index(rig, "Tail")]);
            CutOff(Limbs.Shows[index]);
            Assert.That(Attached(lost), Is.False);

            PutBack(Torso, SEntMan.SpawnAttachedTo(tail, at));
            var made = SEntMan.SpawnAttachedTo(segment, at);
            PutBack(front, made);
            PutBack(made, lost);
            Assert.Multiple(() =>
            {
                Assert.That(SEntMan.GetComponent<HandsComponent>(SPlayer).Count, Is.EqualTo(4), "The tail doesn't hold.");
                Assert.That(Limbs.Shows[index], Is.EqualTo(made));
                Assert.That(SEntMan.GetComponent<MetaDataComponent>(made).EntityName, Is.EqualTo("Rear"));
                Assert.That(Humanoid.BodyRigPresent & 1UL << leg, Is.Not.Zero);
            });
        });
    }

    /// <summary>A chassis limb clicked back on goes where it was, though another place for its kind is free.</summary>
    [Test]
    public async Task ClickedLimbsGoBackWhereTheyWere()
    {
        await Server.WaitAssertion(() =>
        {
            var rig = Fit(Much());
            var limbs = SEntMan.System<WGSyntheticLimbSystem>();
            var legs = new[] { 0, 1 }.Select(n => Limbs.Shows[Find(rig, BodyRigKind.Leg, BodyRigSide.Left, n)]).ToList();
            var places = legs.ToDictionary(leg => leg, leg => _bodies.GetParentPartAndSlotOrNull(leg)!.Value);
            Assert.That(places[legs[0]].Parent, Is.Not.EqualTo(places[legs[1]].Parent));
            foreach (var leg in legs)
            {
                CutOff(leg);
            }

            foreach (var leg in legs)
            {
                Assert.That(limbs.TryFindSocket(SPlayer, (leg, SEntMan.GetComponent<BodyPartComponent>(leg)), out var parent, out var slot), Is.True);
                Assert.That((parent, slot), Is.EqualTo((places[leg].Parent, places[leg].Slot)));
            }

            // A limb that was never its own takes the first that is free.
            var other = SEntMan.SpawnAttachedTo("LeftLegIPC", SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates);
            Assert.That(limbs.TryFindSocket(SPlayer, (other, SEntMan.GetComponent<BodyPartComponent>(other)), out _, out _), Is.True);
        });
    }

    /// <summary>An arm that comes with a hand brings it where the body lacks one, and nowhere else.</summary>
    [Test]
    public async Task ArmsBringTheirHand()
    {
        await Server.WaitAssertion(() =>
        {
            var rig = Fit(Much());
            var part = Find(rig, BodyRigKind.Arm, BodyRigSide.Left, 1);
            var hand = rig.Parts.FindIndex(p => p.Parent == part);
            var names = SEntMan.GetComponent<HandsComponent>(SPlayer).Hands.Keys.ToList();
            int Slots() => _bodies.GetBodyChildren(SPlayer).Sum(p => p.Component.Children.Count);
            var slots = Slots();
            CutOff(Limbs.Shows[part]);

            var arm = SEntMan.SpawnAttachedTo(CyberArm, SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates);
            PutBack(Torso, arm);
            Assert.Multiple(() =>
            {
                Assert.That(SEntMan.GetComponent<HandsComponent>(SPlayer).Hands.Keys, Is.EquivalentTo(names));
                Assert.That(_bodies.GetParentPartOrNull(Limbs.Shows[hand]), Is.EqualTo(arm));
                Assert.That(_bodies.GetBodyPartChildren(arm).Count(p => p.Component.PartType == BodyPartType.Hand), Is.EqualTo(1));
                Assert.That(Slots(), Is.EqualTo(slots), "A slot was made that is none of the body's.");
            });
        });
        await RunTicks(5);

        // An arm of a body that has no hand there has none.
        await Server.WaitAssertion(() =>
        {
            var rig = _human.Clone();
            var part = Find(rig, BodyRigKind.Arm, BodyRigSide.Left);
            rig.Parts[rig.Parts.FindIndex(p => p.Parent == part && p.Kind == BodyRigKind.Hand)].Kind = BodyRigKind.None;
            Fit(rig);
            CutOff(Limbs.Shows[part]);
            PutBack(Torso, SEntMan.SpawnAttachedTo(CyberArm, SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates));
            Assert.That(SEntMan.GetComponent<HandsComponent>(SPlayer).Count, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task OnlyWhatWasLostGoesOn()
    {
        await Server.WaitAssertion(() =>
        {
            var rig = Fit(Much());
            var arm = Limbs.Shows[Find(rig, BodyRigKind.Arm, BodyRigSide.Right)];
            var foot = Limbs.Shows[Find(rig, BodyRigKind.Foot, BodyRigSide.Left)];
            CutOff(arm);
            Assert.That(Operate(TreatStump, Torso), Is.True);

            var other = SEntMan.SpawnAttachedTo(LeftArm, SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates);
            Assert.Multiple(() =>
            {
                Assert.That(Operate(Reattach, Torso, other), Is.False, "The other side's arm goes on.");
                Assert.That(Attached(other), Is.False);
                Assert.That(Valid(Reattach, Limbs.Shows[Index(rig, "Front")]), Is.False);
            });

            // A foot fits on the body, but not on the torso.
            var leg = _bodies.GetParentPartOrNull(foot)!.Value;
            CutOff(foot);
            Assert.That(Operate(Reattach, Torso, foot), Is.False);
            Assert.That(Attached(foot), Is.False);
            PutBack(leg, foot);
        });
    }

    /// <summary>A body nobody customized has the surgeries it always had, and a custom one the same where they fit.</summary>
    [Test]
    public async Task OrdinarySurgeryStillWorks()
    {
        await Server.WaitAssertion(() =>
        {
            SEntMan.System<StandingStateSystem>().Down(SPlayer);
            var arm = _bodies.GetBodyChildrenOfType(SPlayer, BodyPartType.Arm, symmetry: BodyPartSymmetry.Left).Single().Id;
            CutOff(arm);
            Assert.That(Operate(TreatStump, Torso), Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(Valid(Reattach, Torso), Is.False);
                Assert.That(Operate(AttachLeftArm, Torso, arm), Is.True);
                Assert.That(Attached(arm), Is.True);
            });

            var rig = Fit(_human.Clone());
            var part = Find(rig, BodyRigKind.Arm, BodyRigSide.Left);
            CutOff(arm);
            Assert.That(Operate(TreatStump, Torso), Is.True);
            var other = SEntMan.SpawnAttachedTo(LeftArm, SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates);
            Assert.Multiple(() =>
            {
                Assert.That(Operate(AttachLeftArm, Torso, other), Is.True);
                Assert.That(Limbs.Shows[part], Is.EqualTo(other));
                Assert.That(Humanoid.BodyRigPresent & 1UL << part, Is.Not.Zero);
            });
        });
    }

    /// <summary>A limb that goes onto another custom body and back is always described by the one it is on.</summary>
    [Test]
    public async Task LimbBelongsToTheBodyItIsOn()
    {
        await Server.WaitAssertion(() =>
        {
            var rig = Fit(Much());
            var index = Index(rig, "Tail");
            var tail = Limbs.Shows[index];
            var slot = _bodies.GetParentPartAndSlotOrNull(tail)!.Value.Slot;

            var theirs = StudioDocument.Copy(_human);
            Paint(theirs, StudioBody.Add(theirs, 0, "Front"), BodyRigKind.Segment);
            var theirIndex = StudioBody.Add(theirs, 0, "Other");
            Paint(theirs, theirIndex, BodyRigKind.Tail);
            var other = SEntMan.SpawnAttachedTo("MobHuman", SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates);
            SEntMan.GetComponent<HumanoidAppearanceComponent>(other).BodyRig = ServerBodyRigSystem.Hash(theirs);
            _server.FitLimbs(other, ServerBodyRigSystem.Hash(theirs), theirs);
            var otherTorso = SEntMan.GetComponent<BodyComponent>(other).RootContainer.ContainedEntity!.Value;
            var lost = SEntMan.GetComponent<BodyRigLimbsComponent>(other).Shows[theirIndex];
            var otherSlot = _bodies.GetParentPartAndSlotOrNull(lost)!.Value.Slot;
            Assert.That(theirIndex, Is.Not.EqualTo(index));
            Assert.That(_bodies.DetachPart(otherTorso, otherSlot, lost), Is.True);

            Assert.That(_bodies.DetachPart(Torso, slot, tail), Is.True);
            Assert.That(_bodies.AttachPart(otherTorso, otherSlot, tail), Is.True);
            Described(theirIndex, "Other");

            Assert.That(_bodies.DetachPart(otherTorso, otherSlot, tail), Is.True);
            Assert.That(_bodies.AttachPart(Torso, slot, tail), Is.True);
            Described(index, "Tail");

            // The body it came from is taken off while it is on the other.
            Assert.That(_bodies.DetachPart(Torso, slot, tail), Is.True);
            Assert.That(_bodies.AttachPart(otherTorso, otherSlot, tail), Is.True);
            _server.TakeOff((SPlayer, Humanoid));
            Described(theirIndex, "Other");
            Assert.That(SEntMan.HasComponent<BodyRigSocketsComponent>(tail), Is.True);

            void Described(int order, string name)
            {
                Assert.That(SEntMan.GetComponentOrNull<WGLimbComponent>(tail)?.Order, Is.EqualTo(order));
                Assert.That(SEntMan.GetComponent<MetaDataComponent>(tail).EntityName, Is.EqualTo(name));
            }
        });
    }

    /// <summary>A body drawn without a head leaves nothing on the head it still has, which would refuse every limb.</summary>
    [Test]
    public async Task NothingIsLeftOnAHiddenHead()
    {
        await Server.WaitAssertion(() =>
        {
            var rig = StudioDocument.Copy(_human);
            StudioBody.Remove(rig, Find(rig, BodyRigKind.Head, BodyRigSide.Middle));
            Fit(rig);
            var head = _bodies.GetBodyChildrenOfType(SPlayer, BodyPartType.Head).Single().Id;
            Assert.That(SEntMan.HasComponent<BodyRigSocketsComponent>(head), Is.True);

            _server.TakeOff((SPlayer, Humanoid));
            Assert.That(_bodies.GetBodyChildren(SPlayer).Where(part => SEntMan.HasComponent<BodyRigSocketsComponent>(part.Id)), Is.Empty);
        });
    }
}
