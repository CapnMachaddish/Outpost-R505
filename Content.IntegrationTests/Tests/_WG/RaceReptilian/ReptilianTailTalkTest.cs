#nullable enable
using System;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.BodyRig;
using Content.Server._WG.RaceReptilian;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.RaceReptilian;
using Content.Shared.Body.Components;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Gravity;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.UnitTesting.Pool;

namespace Content.IntegrationTests.Tests._WG.RaceReptilian;

/// <summary>A thump is read by those who know Draconic, on the same floor and in reach, and takes a tail and a floor.</summary>
[TestFixture]
[TestOf(typeof(WGTailTalkSystem))]
public sealed class ReptilianTailTalkTest : WolfmedGameTest
{
    private WGTailTalkSystem Talk => SEntMan.System<WGTailTalkSystem>();

    [Test]
    public async Task OnlyDraconicSpeakersInReachReadIt()
    {
        var map = await CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            ReptilianTestFloor.Lay(SEntMan, map, 4);
            var sender = Lizard(map, Vector2.Zero);
            var near = Lizard(map, new Vector2(1f, 1f));
            var far = Lizard(map, new Vector2(4f, 0f));
            var human = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords.Offset(new Vector2(-1f, 0f)));

            var talk = Ent(sender);
            Assert.That(talk.Comp.Range, Is.EqualTo(12f));
            Assert.That(talk.Comp.Cooldown, Is.EqualTo(TimeSpan.FromSeconds(5)));
            talk.Comp.Range = 3f;

            Assert.That(Talk.TryThump(talk, WGTailThump.Danger, out var readers), Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(readers, Is.EquivalentTo(new[] { near }));
                Assert.That(readers, Does.Not.Contain(human), "someone without Draconic read the pattern.");
                Assert.That(readers, Does.Not.Contain(far), "the thump carried too far.");
                Assert.That(Talk.TryThump(talk, WGTailThump.Quiet, out _), Is.False, "a second thump didn't have to wait.");
            });

            talk.Comp.NextThump = TimeSpan.Zero;
            Assert.That(Talk.TryThump(talk, (WGTailThump) 200, out _), Is.False, "a made-up pattern went out.");
            Assert.That(Talk.TryThump(talk, WGTailThump.AllWell, out _), Is.True);
        });
    }

    [Test]
    public async Task NeedsATailAndAFloor()
    {
        var map = await CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            ReptilianTestFloor.Lay(SEntMan, map, 1);
            var lizard = Lizard(map, Vector2.Zero);

            SEntMan.GetComponent<GravityComponent>(map.Grid.Owner).Enabled = false;
            SEntMan.System<SharedGravitySystem>().RefreshWeightless(lizard);
            Assert.That(Talk.TryThump(Ent(lizard), WGTailThump.Help, out _), Is.False, "a floating lizard thumped.");

            SEntMan.GetComponent<GravityComponent>(map.Grid.Owner).Enabled = true;
            SEntMan.System<SharedGravitySystem>().RefreshWeightless(lizard);
            SEntMan.GetComponent<HumanoidAppearanceComponent>(lizard).MarkingSet.RemoveCategory(MarkingCategories.Tail);
            Assert.That(Talk.TryThump(Ent(lizard), WGTailThump.Help, out _), Is.False, "a lizard without a tail thumped.");
        });
    }

    /// <summary>A custom body draws no tail marking, so its tail is the part, and only while it is on.</summary>
    [Test]
    public async Task ACustomBodyThumpsWithItsTailPart()
    {
        var map = await CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            ReptilianTestFloor.Lay(SEntMan, map, 1);
            var lizard = Lizard(map, Vector2.Zero);
            var bodies = SEntMan.System<SharedBodySystem>();

            Fit(lizard, Rig(tail: true));
            var tail = bodies.GetBodyChildrenOfType(lizard, BodyPartType.Tail).Single().Id;
            Assert.That(Talk.TryThump(Ent(lizard), WGTailThump.Help, out _), Is.True, "a custom body with a tail couldn't thump.");

            var torso = SEntMan.GetComponent<BodyComponent>(lizard).RootContainer.ContainedEntity!.Value;
            Assert.That(bodies.DetachPart(torso, "tail", tail), Is.True, "Precondition: the tail stayed on.");
            Ent(lizard).Comp.NextThump = TimeSpan.Zero;
            Assert.That(Talk.TryThump(Ent(lizard), WGTailThump.Help, out _), Is.False, "a custom body thumped a tail it lost.");

            var tailless = Lizard(map, new Vector2(1f, 0f));
            Fit(tailless, Rig(tail: false));
            Assert.That(Talk.TryThump(Ent(tailless), WGTailThump.Help, out _), Is.False,
                "a custom body without a tail thumped the marking it doesn't show.");
        });
    }

    /// <summary>A torso with a head and two legs, and a tail if asked.</summary>
    private static BodyRigData Rig(bool tail)
    {
        var rig = new BodyRigData();
        rig.Parts.Add(Part(BodyRigKind.Torso, -1));
        rig.Parts.Add(Part(BodyRigKind.Head, 0));
        rig.Parts.Add(Part(BodyRigKind.Leg, 0, BodyRigSide.Left));
        rig.Parts.Add(Part(BodyRigKind.Leg, 0, BodyRigSide.Right));
        if (tail)
            rig.Parts.Add(Part(BodyRigKind.Tail, 0));

        return rig;
    }

    private static BodyRigPart Part(BodyRigKind kind, int parent, BodyRigSide side = default)
    {
        return new BodyRigPart
        {
            Name = kind.ToString(),
            Kind = kind,
            Side = side,
            Parent = parent,
            Pixels = new byte[BodyRigRules.SheetBytes(BodyRigRules.FrameSize)],
        };
    }

    private void Fit(EntityUid lizard, BodyRigData rig)
    {
        var hash = BodyRigSystem.Hash(rig);
        SEntMan.GetComponent<HumanoidAppearanceComponent>(lizard).BodyRig = hash;
        SEntMan.System<BodyRigSystem>().FitLimbs(lizard, hash, rig);
    }

    private EntityUid Lizard(TestMapData map, Vector2 offset)
    {
        var lizard = SEntMan.SpawnAttachedTo("MobReptilian", map.GridCoords.Offset(offset));
        SEntMan.GetComponent<HumanoidAppearanceComponent>(lizard).MarkingSet.RemoveCategory(MarkingCategories.Tail);
        SEntMan.System<SharedHumanoidAppearanceSystem>().AddMarking(lizard, "LizardTailSmooth", Color.Green, forced: true);
        return lizard;
    }

    private Entity<WGTailTalkComponent> Ent(EntityUid lizard)
    {
        return (lizard, SEntMan.GetComponent<WGTailTalkComponent>(lizard));
    }
}
