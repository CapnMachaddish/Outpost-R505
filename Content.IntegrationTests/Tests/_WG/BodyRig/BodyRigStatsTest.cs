using System.Collections.Generic;
using System.Linq;
using Content.Client._WG.BodyRig.UI;
using Content.Client._WG.CharacterStudio;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared._WG.BodyRig;
using Content.Shared.Humanoid;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Physics;
using ClientBodyRigSystem = Content.Client._WG.BodyRig.BodyRigSystem;
using ServerBodyRigSystem = Content.Server._WG.BodyRig.BodyRigSystem;

namespace Content.IntegrationTests.Tests._WG.BodyRig;

/// <summary>What players are told a custom body comes to is what it comes to.</summary>
[TestOf(typeof(BodyRigShapeSystem))]
public sealed class BodyRigStatsTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    private BodyRigData _human = default!;

    public override async Task Setup()
    {
        await base.Setup();
        await Client.WaitPost(() => _human = CEntMan.System<ClientBodyRigSystem>().Template("Human", Sex.Male)!);
    }

    private static List<BodyRigStat> Stats(IEntityManager entMan, BodyRigData rig)
    {
        return entMan.System<BodyRigShapeSystem>().Stats(rig, BodyRigSize.Dimensions(rig).Scale(1, 1), "Human");
    }

    private BodyRigData Large()
    {
        var rig = _human.Clone();
        var part = new BodyRigPart { Name = "Block", Kind = BodyRigKind.None, Parent = 0, Pixels = (byte[]) rig.Parts[0].Pixels.Clone() };
        System.Array.Fill(part.Pixels, (byte) 255);
        rig.Parts.Add(part);
        return rig;
    }

    private BodyRigData FourLegs()
    {
        var rig = StudioDocument.Copy(_human);
        foreach (var side in new[] { BodyRigSide.Left, BodyRigSide.Right })
        {
            StudioBody.Duplicate(rig, rig.Parts.FindIndex(p => p.Kind == BodyRigKind.Leg && p.Side == side), n => $"Hind {n}");
        }

        return rig;
    }

    /// <summary>Four legs that thin out the arms, with a tail and a segment that they don't.</summary>
    private BodyRigData FourLegsAndTail()
    {
        var rig = FourLegs();
        foreach (var kind in new[] { BodyRigKind.Tail, BodyRigKind.Segment })
        {
            rig.Parts.Add(new BodyRigPart { Name = $"Spare {kind}", Kind = kind, Parent = 0, Pixels = (byte[]) rig.Parts[0].Pixels.Clone() });
        }

        return rig;
    }

    private BodyRigData TorsoOnly()
    {
        var rig = _human.Clone();
        rig.Parts.RemoveAll(p => p.Kind != BodyRigKind.Torso);
        return rig;
    }

    /// <summary>A human's body differs from a human's in nothing.</summary>
    [Test]
    public async Task HumansAreHuman()
    {
        await Client.WaitAssertion(() =>
        {
            Assert.That(Stats(CEntMan, _human).Where(s => s.Tone != BodyRigStatTone.Same), Is.Empty);
        });
    }

    /// <summary>The server goes by the numbers the client shows.</summary>
    [Test]
    public async Task StatsAreTrue()
    {
        BodyRigData[] rigs = { Large(), FourLegs(), TorsoOnly(), FourLegsAndTail() };
        var shown = new List<BodyRigStat>[rigs.Length];
        await Client.WaitPost(() =>
        {
            for (var i = 0; i < rigs.Length; i++)
            {
                shown[i] = Stats(CEntMan, rigs[i]);
            }
        });

        await Server.WaitAssertion(() =>
        {
            var server = SEntMan.System<ServerBodyRigSystem>();
            var shape = SEntMan.System<BodyRigShapeSystem>();
            var own = SEntMan.GetComponent<FixturesComponent>(SPlayer).Fixtures[BodyRigShapeSystem.BodyFixture].Shape.Radius;
            for (var i = 0; i < rigs.Length; i++)
            {
                var rig = rigs[i];
                float Number(string id) => shown[i].Single(s => s.Id == id).Number;
                var humanoid = SEntMan.GetComponent<HumanoidAppearanceComponent>(SPlayer);
                humanoid.BodyRig = ServerBodyRigSystem.Hash(rig);
                server.FitLimbs(SPlayer, humanoid.BodyRig, rig);
                var fixtures = SEntMan.GetComponent<FixturesComponent>(SPlayer).Fixtures;
                var hit = fixtures.TryGetValue(BodyRigShapeSystem.HitFixture, out var outer) ? outer : fixtures[BodyRigShapeSystem.BodyFixture];
                Assert.Multiple(() =>
                {
                    Assert.That(Number("target"), Is.EqualTo(hit.Shape.Radius / own * 100).Within(0.51f));
                    Assert.That(Number("weight"), Is.EqualTo(shape.Size(SPlayer) * 100).Within(0.51f));
                    Assert.That(Number("food"), Is.EqualTo(shape.Appetite(SPlayer) * 100).Within(0.51f));
                    Assert.That(Number("air"), Is.EqualTo(System.MathF.Max(1f, shape.Needs(SPlayer)) * 100).Within(0.51f));
                    Assert.That(Number("burden"), Is.EqualTo((1 - shape.Burden(SPlayer, 0.9f, 1f).Walk) * 1000).Within(0.51f));
                    Assert.That(shown[i], Is.EqualTo(Stats(SEntMan, rig)), "The two sides differ.");
                    foreach (var stat in shown[i].Where(s => s.Id is "limb" or "limb-bare"))
                    {
                        var index = rig.Parts.FindIndex(p => p.Name == stat.Name);
                        // CharacterSize multiplies every limb by the body's size toughness on top of the custom body's own.
                        Assert.That(stat.Number, Is.EqualTo(server.Toughness(rig, index) * shape.Toughness(SPlayer) * 100).Within(0.51f), stat.Name);
                    }
                });
            }
        });

        Assert.Multiple(() =>
        {
            float Four(string id) => shown[1].Single(s => s.Id == id).Number;
            Assert.That(Four("speed"), Is.EqualTo(100));
            Assert.That(Four("leg-loss"), Is.EqualTo(75));
            Assert.That(Four("limb-share"), Is.LessThan(100));
            Assert.That(shown[1].Single(s => s.Id == "limb-share").Tone, Is.EqualTo(BodyRigStatTone.Note), "The limbs below include it.");
            Assert.That(shown[3].Single(s => s.Name == "Spare Tail").Number, Is.GreaterThanOrEqualTo(100));
            Assert.That(shown[3].Single(s => s.Name == "Spare Segment").Number, Is.GreaterThanOrEqualTo(100));
            Assert.That(shown[3].Where(s => s.Id is "limb" or "limb-bare" && !s.Name.StartsWith("Spare")).Select(s => s.Number),
                Has.All.LessThan(100));
            Assert.That(shown[2].Select(s => s.Id), Is.SupersetOf(new[]
            {
                "no-legs", "no-hats", "no-helmet", "hidden-head", "no-gloves", "no-shoes", "no-armband",
            }));
            Assert.That(shown[2].Single(s => s.Id == "speed").Number, Is.EqualTo(70));
        });
    }

    /// <summary>Every line is written out, and only what differs from a human is listed beside the creator's preview.</summary>
    [Test]
    public async Task LinesAreWritten()
    {
        await Client.WaitAssertion(() =>
        {
            foreach (var rig in new[] { Large(), FourLegs(), TorsoOnly() })
            {
                foreach (var id in Stats(CEntMan, rig).Select(s => s.Id).Append("implants").Append("limb-bare").Distinct())
                {
                    foreach (var suffix in new[] { "", "-value", "-tooltip" })
                    {
                        Assert.That(Loc.TryGetString($"wg-body-rig-stat-{id}{suffix}", out _,
                            ("number", 1f), ("sign", "plus"), ("extra", 1f), ("name", "Arm")), Is.True, $"{id}{suffix}");
                    }
                }

                var all = new BodyRigStatsPanel(false);
                var some = new BodyRigStatsPanel(true);
                all.Show(rig, BodyRigSize.Dimensions(rig).Scale(1, 1), "Human");
                some.Show(rig, BodyRigSize.Dimensions(rig).Scale(1, 1), "Human");
                Assert.That(some.Stats, Is.Not.Empty);
                Assert.That(some.Stats, Has.None.Matches<BodyRigStat>(s => s.Tone == BodyRigStatTone.Same));
                Assert.That(all.Stats, Is.SupersetOf(some.Stats));
                // Nothing has more than two decimals.
                foreach (var line in all.Children.OfType<BoxContainer>())
                {
                    var texts = line.Children.OfType<Label>().Select(l => l.Text).Append(line.ToolTip);
                    Assert.That(texts, Has.None.Match(@"[.,]\d{3}"));
                }

                // A line each, under the names of their groups.
                Assert.That(all.Children.Count(c => c is BoxContainer), Is.EqualTo(all.Stats.Count));
                Assert.That(all.Children.Where(c => c is BoxContainer).Select(c => c.MouseFilter),
                    Has.All.EqualTo(Control.MouseFilterMode.Pass), "A line shows no tooltip.");
            }

            var human = new BodyRigStatsPanel(true);
            human.Show(_human, BodyRigSize.Dimensions(_human).Scale(1, 1), "Human");
            Assert.That(human.Stats, Is.Empty);
            Assert.That(human.ChildCount, Is.EqualTo(1), "It says so.");
        });
    }
}
