#nullable enable
using System.Linq;
using Content.Client._WG.Synthetics;
using Content.IntegrationTests.Tests._WG.EngineCompat;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.BodyRig;
using Content.Server._WG.Synthetics;
using Content.Server._WG.Wolfmed.Hud;
using Content.Shared._Onyx.Wounds;
using Content.Shared._Shitmed.Targeting;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.Synthetics;
using Content.Shared._WG.Wolfmed.Hud;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Cuffs;
using Content.Shared.Cuffs.Components;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Humanoid;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Synthetics;

/// <summary>The chassis panel and the readout of a synthetic with a custom body: its own limbs, all of them, by name.</summary>
[TestFixture]
public sealed class WGChassisPanelCustomBodyTest : WolfmedGameTest
{
    public override PoolSettings PoolSettings => PsDisconnected;

    private const string Missing = "wolfmed-synthetic-line-limb-detached";

    private BodyRigLimbsComponent _limbs = default!;
    private BodyRigData _rig = default!;

    /// <summary>A quadruped: holding forelegs on the chest; hind legs of one name a side and a holding tail on the hindquarters.</summary>
    private EntityUid Quadruped(string kind, EntityCoordinates at)
    {
        _rig = new BodyRigData();
        Add("Chest", BodyRigKind.Torso, -1);
        Add("Head", BodyRigKind.Head, 0);
        Add("Hindquarters", BodyRigKind.Segment, 0);
        foreach (var side in new[] { BodyRigSide.Left, BodyRigSide.Right })
        {
            Add($"{side} foreleg", BodyRigKind.Leg, 0, side, BodyRigAbility.Holds);
            Add("Hind leg", BodyRigKind.Leg, 2, side);
            Add("Hind leg", BodyRigKind.Leg, 2, side);
        }

        Add("Tail", BodyRigKind.Tail, 2, abilities: BodyRigAbility.Holds);

        var body = SEntMan.SpawnAttachedTo(kind, at);
        var hash = BodyRigSystem.Hash(_rig);
        SEntMan.GetComponent<HumanoidAppearanceComponent>(body).BodyRig = hash;
        SEntMan.System<BodyRigSystem>().FitLimbs(body, hash, _rig);
        _limbs = SEntMan.GetComponent<BodyRigLimbsComponent>(body);
        return body;

        void Add(string name, BodyRigKind part, int parent, BodyRigSide side = BodyRigSide.Middle, BodyRigAbility abilities = BodyRigAbility.None)
        {
            _rig.Parts.Add(new BodyRigPart
            {
                Name = name,
                Kind = part,
                Parent = parent,
                Side = side,
                Abilities = abilities,
                Pixels = new byte[BodyRigRules.SheetBytes(_rig.Canvas)],
            });
        }
    }

    private EntityUid Limb(string name, int skip = 0)
    {
        return _limbs.Shows[Enumerable.Range(0, _rig.Parts.Count).Where(i => _rig.Parts[i].Name == name).Skip(skip).First()];
    }

    private WGChassisPanelState State(EntityUid body)
    {
        var hud = SEntMan.EnsureComponent<WolfmedSyntheticHudComponent>(body);
        SEntMan.System<WolfmedSyntheticHudSystem>().Refresh((body, hud));
        return SEntMan.System<WGChassisPanelSystem>().BuildState(body);
    }

    [Test]
    public async Task EveryLimbIsListed()
    {
        var map = await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var body = Quadruped("MobIPC", map.GridCoords);
            var state = State(body);
            var hud = SEntMan.GetComponent<WolfmedSyntheticHudComponent>(body);
            Assert.Multiple(() =>
            {
                Assert.That(state.Parts.Select(p => (p.Slot, p.Label)), Is.EqualTo(new[]
                {
                    (TargetBodyPart.Head, ""),
                    (TargetBodyPart.Torso, ""),
                    (TargetBodyPart.LeftLeg, "Left foreleg"),
                    (TargetBodyPart.LeftLeg, "Hind leg 2"),
                    (TargetBodyPart.LeftLeg, "Hind leg 3"),
                    (TargetBodyPart.RightLeg, "Right foreleg"),
                    (TargetBodyPart.RightLeg, "Hind leg 2"),
                    (TargetBodyPart.RightLeg, "Hind leg 3"),
                    (TargetBodyPart.Groin, "Hindquarters"),
                    (TargetBodyPart.Groin, "Tail"),
                }));
                Assert.That(state.Parts.All(p => p.Attached && p.Working && p.Part != null), Is.True);
                Assert.That(state.Parts.Skip(2).All(p => p.CanDetach), Is.True);
                Assert.That(hud.Faults.Where(f => f.Line == Missing), Is.Empty, "It never had arms or feet.");
                Assert.That(state.Organs.Select(o => o.Slot), Is.SupersetOf(new[] { "eyes", "posbrain", "pump" }));
            });

            // A fault is that of the limb it is on, not of every limb of the zone.
            var cut = new DamageSpecifier(Server.ResolveDependency<IPrototypeManager>().Index<DamageTypePrototype>("Slash"), 20);
            Assert.That(SEntMan.System<WoundDamageRoutingSystem>().TryApplyPartDamage(body, Limb("Hind leg"), cut, ignoreResistances: true), Is.True);
            state = State(body);
            Assert.Multiple(() =>
            {
                Assert.That(state.Parts.Single(p => p.Faults.Count > 0).Part, Is.EqualTo(SEntMan.GetNetEntity(Limb("Hind leg"))));
                Assert.That(hud.Faults.Select(f => f.Name), Does.Contain("Hind leg 2"));
            });

            // What is lost is reported, all that came off with it too, and nothing else.
            Assert.That(SEntMan.System<WGChassisPanelSystem>().TryDetach(body, Limb("Hindquarters"), body), Is.True);
            state = State(body);
            Assert.Multiple(() =>
            {
                Assert.That(state.Parts, Has.Count.EqualTo(10));
                Assert.That(state.Parts.Where(p => !p.Attached).Select(p => p.Label),
                    Is.EqualTo(new[] { "Hind leg 2", "Hind leg 3", "Hind leg 2", "Hind leg 3", "Hindquarters", "Tail" }));
                Assert.That(hud.Faults.Where(f => f.Line == Missing).Select(f => (f.Part, f.Name)), Is.EquivalentTo(new[]
                {
                    (TargetBodyPart.LeftLeg, "Hind leg 2"), (TargetBodyPart.LeftLeg, "Hind leg 3"),
                    (TargetBodyPart.RightLeg, "Hind leg 2"), (TargetBodyPart.RightLeg, "Hind leg 3"),
                    (TargetBodyPart.Groin, "Hindquarters"), (TargetBodyPart.Groin, "Tail"),
                }));
            });

            // A body nobody customized is still reported by its slots.
            var plain = SEntMan.SpawnAttachedTo("MobIPC", map.GridCoords);
            var arm = SEntMan.System<SharedBodySystem>().GetBodyChildrenOfType(plain, BodyPartType.Arm).First();
            Assert.That(SEntMan.System<WGChassisPanelSystem>().TryDetach(plain, arm.Id, plain), Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(State(plain).Parts, Has.Count.EqualTo(10));
                Assert.That(SEntMan.GetComponent<WolfmedSyntheticHudComponent>(plain).Faults.Count(f => f.Line == Missing), Is.GreaterThan(0));
                Assert.That(SEntMan.GetComponent<WolfmedSyntheticHudComponent>(plain).Faults.All(f => f.Name == ""), Is.True);
            });
        });
    }

    /// <summary>A segment isolated cuts the limbs on it, which come back with it and not before.</summary>
    [Test]
    public async Task SegmentsTakeTheirLimbs()
    {
        var map = await CreateTestMap();
        EntityUid body = default, leg = default, segment = default;
        await Server.WaitAssertion(() =>
        {
            body = Quadruped("MobIPC", map.GridCoords);
            var panel = SEntMan.System<WGChassisPanelSystem>();
            leg = Limb("Hind leg");
            segment = Limb("Hindquarters");
            bool Isolated(EntityUid part) => SEntMan.HasComponent<WGIsolatedPartComponent>(part);

            Assert.That(panel.SetIsolated(body, segment, true, body), Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(new[] { segment, leg, Limb("Tail") }.All(Isolated), Is.True);
                Assert.That(Isolated(Limb("Left foreleg")), Is.False);
                Assert.That(panel.SetIsolated(body, leg, false, body), Is.False, "What carries it is still cut.");
                Assert.That(State(body).Parts.Count(p => p.Isolated), Is.EqualTo(6));
            });

            // Taken off and clicked back on, it isn't a way round that.
            var bodies = SEntMan.System<SharedBodySystem>();
            var slot = bodies.GetParentPartAndSlotOrNull(leg)!.Value.Slot;
            Assert.That(panel.TryDetach(body, leg, body), Is.True);
            Assert.That(Isolated(leg), Is.False);
            Assert.That(SEntMan.System<WGSyntheticLimbSystem>().TryReattach(body, leg, segment, slot, body), Is.True);
        });

        await RunSeconds(2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<WGIsolatedPartComponent>(leg), Is.True);
            Assert.That(SEntMan.System<WGChassisPanelSystem>().SetIsolated(body, segment, false, body), Is.True);
            Assert.That(_limbs.Shows.Values.Any(limb => SEntMan.HasComponent<WGIsolatedPartComponent>(limb)), Is.False);
        });
    }

    /// <summary>Cutting a limb that holds things, or what one hangs from, would let the cuffs fall off it.</summary>
    [Test]
    public async Task CuffsHoldEveryHolder()
    {
        var map = await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var body = Quadruped("MobIPC", map.GridCoords);
            var panel = SEntMan.System<WGChassisPanelSystem>();
            var cuffs = SEntMan.SpawnAttachedTo("Handcuffs", map.GridCoords);
            Assert.That(SEntMan.System<SharedCuffableSystem>().TryAddNewCuffs(body, body, cuffs), Is.True);
            Assert.That(SEntMan.GetComponent<CuffableComponent>(body).CuffedHandCount, Is.GreaterThan(0));
            Assert.Multiple(() =>
            {
                Assert.That(panel.SetIsolated(body, Limb("Left foreleg"), true, body), Is.False);
                Assert.That(panel.SetIsolated(body, Limb("Hindquarters"), true, body), Is.False, "The tail holds.");
                Assert.That(panel.SetIsolated(body, Limb("Hind leg"), true, body), Is.True);
                Assert.That(SEntMan.GetComponent<CuffableComponent>(body).CuffedHandCount, Is.GreaterThan(0));
            });
        });
    }

    /// <summary>Rows of one slot are picked one by one, the doll picks all, and shows the worst of those attached.</summary>
    [Test]
    public async Task WindowTellsLimbsApart()
    {
        WGChassisPanelState state = new();
        Add(TargetBodyPart.Torso, "");
        Add(TargetBodyPart.LeftLeg, "Left foreleg");
        Add(TargetBodyPart.LeftLeg, "Left hind leg", 0.4f);
        Add(TargetBodyPart.RightLeg, "Right foreleg", attached: false);
        Add(TargetBodyPart.RightLeg, "Right hind leg");
        Add(TargetBodyPart.Groin, "Tail", 0.2f);

        void Add(TargetBodyPart slot, string label, float integrity = 1f, bool attached = true)
        {
            state.Parts.Add(new WGChassisPartEntry
            {
                Part = attached ? new NetEntity(state.Parts.Count + 1) : null,
                Slot = slot,
                Label = label,
                Name = "wolfmed-synthetic-part-torso",
                Attached = attached,
                Working = attached,
                Integrity = integrity,
            });
        }

        WGChassisPanelWindow? window = null;
        await Client.WaitPost(() =>
        {
            window = new WGChassisPanelWindow();
            window.OpenCentered();
            window.Update(state);
        });
        await RunTicksSync(3);

        await Client.WaitAssertion(() =>
        {
            var panel = window!;
            int[] Lit() => Enumerable.Range(0, panel.Parts.Count)
                .Where(i => WGChassisPanelWindowTest.Background(panel.Parts[i].Cells[0]) == WGChassisPanelWindowTest.SelectedBackground)
                .ToArray();

            var doll = WGChassisPanelWindow.BuildDoll(state.Parts);
            Assert.Multiple(() =>
            {
                Assert.That(panel.Parts.Select(row => row.Name.Text).Skip(1),
                    Is.EqualTo(new[] { "LEFT FORELEG", "LEFT HIND LEG", "RIGHT FORELEG", "RIGHT HIND LEG", "TAIL" }));
                Assert.That(panel.Parts[0].Name.Text, Is.EqualTo("TORSO"));
                Assert.That(panel.Parts.Select(row => !row.Isolate.Disabled), Is.EqualTo(new[] { false, true, true, false, true, true }));
                Assert.That(doll[TargetBodyPart.LeftLeg], Is.EqualTo(TargetIntegrity.ModeratelyWounded));
                Assert.That(doll[TargetBodyPart.RightLeg], Is.EqualTo(TargetIntegrity.Healthy), "One is still on.");
                Assert.That(doll[TargetBodyPart.Groin], Is.EqualTo(TargetIntegrity.HeavilyWounded));
            });

            WGChassisPanelWindowTest.ClickCell(panel.Parts[2].Cells[0]);
            Assert.That(Lit(), Is.EqualTo(new[] { 2 }));
            WGChassisPanelWindowTest.ClickCell(panel.Parts[1].Cells[0]);
            Assert.That(Lit(), Is.EqualTo(new[] { 1 }));
            WGChassisPanelWindowTest.ClickCell(panel.Parts[1].Cells[0]);
            Assert.That(Lit(), Is.Empty);
            panel.PickFromDoll(TargetBodyPart.LeftLeg);
            Assert.That(Lit(), Is.EqualTo(new[] { 1, 2 }));
            panel.PickFromDoll(TargetBodyPart.Groin);
            Assert.That(Lit(), Is.EqualTo(new[] { 5 }));
        });

        await Client.WaitPost(() => window!.Teardown());
    }
}
