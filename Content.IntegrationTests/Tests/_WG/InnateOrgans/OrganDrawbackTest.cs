#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client._WG.Wolfmed.Medical;
using Content.Server._WG.InnateOrgans;
using Content.Server._WG.Synthetics;
using Content.Server._WG.Wolfmed.Life;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Body.Components;
using Content.Server.Body.Systems;
using Content.Server.Humanoid;
using Content.Server.Medical;
using Content.Server.Temperature.Components;
using Content.Shared._Onyx.Medical;
using Content.Shared._Onyx.Wounds;
using Content.Shared._WG.Augments;
using Content.Shared._WG.InnateOrgans;
using Content.Shared._WG.Synthetics;
using Content.Shared.Atmos;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Damage;
using Content.Shared.FixedPoint;
using Content.Shared.Inventory;
using Content.Shared.MedicalScanner;
using Content.Shared.Movement.Components;
using Content.Shared.Preferences;
using Content.Shared.Temperature.Components;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.InnateOrgans;

/// <summary>The organs that give points back do what they give them back for.</summary>
[TestFixture]
[TestOf(typeof(OrganDrawbackSystem))]
public sealed class OrganDrawbackTest
{
    private static EntityUid Spawn(IEntityManager ent, string mob, EntityCoordinates at, params string[] organs)
    {
        var body = ent.SpawnAttachedTo(mob, at);
        ent.System<HumanoidAppearanceSystem>().LoadProfile(body,
            HumanoidCharacterProfile.DefaultWithSpecies(mob["Mob".Length..])
                .WithInnateOrgans(organs.Select(organ => new WGOrganPick(organ, organ == "WGNoisyServos" ? WGAugmentSlot.LeftLeg : WGAugmentSlot.Chest)).ToList()));
        return body;
    }

    /// <summary>A leaky pump loses fluid and makes none down to its floor, where it works again, and stops with the pump.</summary>
    [TestCase("MobIPC", "WGLeakyPump", "pump")]
    [TestCase("MobSynth", "WGLeakyCoolantPump", "heart")]
    public async Task LeakyPumpTest(string mob, string organ, string slot)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            var ent = server.EntMan;
            var bodies = ent.System<SharedBodySystem>();
            var blood = ent.System<BloodstreamSystem>();
            var life = ent.System<WolfmedLifeSystem>();
            var drawbacks = ent.System<OrganDrawbackSystem>();
            var body = Spawn(ent, mob, map.GridCoords, organ);
            var pump = ent.GetComponent<WGLeakyPumpComponent>(body);
            FixedPoint2 most = ent.GetComponent<BloodstreamComponent>(body).BloodMaxVolume;
            var volume = most.Float();
            Assert.That(life.BloodRegenFactor(body), Is.Zero);

            drawbacks.Leak((body, pump), TimeSpan.FromMinutes(10));
            Assert.That(blood.GetBloodLevelPercentage(body), Is.EqualTo(1f - 30f / volume).Within(0.01));

            for (var i = 0; i < 120; i++)
                drawbacks.Leak((body, pump), TimeSpan.FromMinutes(1));
            Assert.That(blood.GetBloodLevelPercentage(body), Is.EqualTo(pump.Floor).Within(0.02), "It never leaks dry.");
            Assert.That(life.BloodRegenFactor(body), Is.GreaterThan(0f));

            blood.TryModifyBloodLevel(body, FixedPoint2.New(volume));
            Assert.That(drawbacks.IsLeaking(body), Is.True);
            bodies.RemoveOrgan(bodies.GetBodyOrgans(body).Single(found => found.Component.SlotId == slot).Id);
            Assert.That(ent.HasComponent<WGLeakyPumpComponent>(body), Is.False);
            ent.DeleteEntity(map.MapUid);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>A hungry cell takes half the chassis's ordinary drain on top, whichever way it drains.</summary>
    [TestCase("MobIPC", 0.65f)]
    [TestCase("MobSynth", 0.4f)]
    public async Task HungryCellTest(string mob, float rate)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        EntityUid body = default;
        await server.WaitPost(() => body = Spawn(server.EntMan, mob, map.GridCoords, "WGHungryCell"));
        await pair.RunSeconds(2); // a synth gets its cell on its first power tick
        await server.WaitAssertion(() =>
        {
            var ent = server.EntMan;
            Assert.That(ent.System<WGChassisPanelSystem>().TryGetCell(body, out var cell), Is.True);
            var before = cell!.Value.Comp.CurrentCharge;
            ent.System<OrganDrawbackSystem>().Drain((body, ent.GetComponent<WGHungryCellComponent>(body)), TimeSpan.FromSeconds(100));
            Assert.That(before - cell.Value.Comp.CurrentCharge, Is.EqualTo(rate * 50f).Within(0.5));
            ent.DeleteEntity(map.MapUid);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Thin blood takes longer to clot in the same wound, and does clot.</summary>
    [Test]
    public async Task ThinBloodTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            var ent = server.EntMan;
            var bodies = ent.System<SharedBodySystem>();
            double ClotTime(EntityUid body)
            {
                var arm = bodies.GetBodyChildrenOfType(body, BodyPartType.Arm).First().Id;
                var wound = ent.System<WoundSystem>().CreateOrMergeWound(arm, "SlashWound", 20)!.Value;
                var bleed = ent.GetComponent<WoundBleedingComponent>(wound);
                return (bleed.AutomaticClottingAt!.Value - bleed.AutomaticClottingStartedAt!.Value).TotalSeconds;
            }

            var usual = ClotTime(Spawn(ent, "MobHuman", map.GridCoords));
            var thin = Spawn(ent, "MobHuman", map.GridCoords, "WGThinBlood");
            Assert.That(ClotTime(thin), Is.EqualTo(usual * ent.GetComponent<WGThinBloodComponent>(thin).ClotTime).Within(0.1));
            ent.DeleteEntity(map.MapUid);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>A hit too light to break a bone breaks glass ones at once.</summary>
    [Test]
    public async Task GlassBonesTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            var ent = server.EntMan;
            var fractures = ent.System<WoundFractureSystem>();
            // Under the lowest grade for an ordinary bone, over it for a glass one. Whether it breaks is still a roll.
            int Breaks(params string[] organs)
            {
                var breaks = 0;
                for (var i = 0; i < 60; i++)
                {
                    var body = Spawn(ent, "MobHuman", map.GridCoords, organs);
                    var arm = ent.System<SharedBodySystem>().GetBodyChildrenOfType(body, BodyPartType.Arm).First().Id;
                    var hit = new DamageSpecifier { DamageDict = { ["Blunt"] = 10 } };
                    var applied = new PartDamageAppliedEvent(body, arm, hit);
                    var part = (arm, ent.GetComponent<WoundableComponent>(arm));
                    fractures.HandlePartDamageApplied(part, ref applied);
                    if (fractures.GetFracture(arm) != null)
                        breaks++;
                    ent.DeleteEntity(body);
                }

                return breaks;
            }

            Assert.That(Breaks(), Is.Zero);
            Assert.That(Breaks("WGGlassBones"), Is.GreaterThan(0));
            ent.DeleteEntity(map.MapUid);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Noisy servos drown the shoes, and neither the bay nor the panel gives them up.</summary>
    [TestCase("MobIPC")]
    [TestCase("MobSynth")]
    public async Task NoisyServosTest(string mob)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            var ent = server.EntMan;
            var bodies = ent.System<SharedBodySystem>();
            var bays = ent.System<WGChassisBaySystem>();
            var body = Spawn(ent, mob, map.GridCoords, "WGNoisyServos");
            Assert.That(ent.GetComponent<FootstepModifierComponent>(body).FootstepSoundCollection, Is.Not.Null);
            var servos = bodies.GetBodyOrgans(body).Single(organ => organ.Component.SlotId == "wg_innate_servos").Id;

            var chassis = ent.GetComponent<WGChassisComponent>(body);
            chassis.BayOpen = true;
            Assert.That(bays.GetComponents(body), Has.No.Member(servos));
            Assert.That(bays.TryPull((body, chassis), servos, body), Is.False);
            Assert.That(ent.System<WGChassisPanelSystem>().BuildState(body).Organs.Select(organ => organ.Slot), Has.No.Member("wg_innate_servos"));

            var leg = ent.GetComponent<TransformComponent>(servos).ParentUid;
            var (on, slot) = bodies.GetParentPartAndSlotOrNull(leg)!.Value;
            Assert.That(bodies.DetachPart(on, slot, leg), Is.True);
            Assert.That(ent.HasComponent<FootstepModifierComponent>(body), Is.False);
            ent.DeleteEntity(map.MapUid);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>The analyzer tells a medic what a picked organ means and where it is, and keeps private ones to itself.</summary>
    [Test]
    public async Task AnalyzerTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            var ent = server.EntMan;
            var body = ent.SpawnAttachedTo("MobHuman", map.GridCoords);
            ent.System<HumanoidAppearanceSystem>().LoadProfile(body, HumanoidCharacterProfile.DefaultWithSpecies("Human").WithInnateOrgans(new List<WGOrganPick>
            {
                new("WGPlasmaLungs", WGAugmentSlot.Chest),
                new("WGThinBlood", WGAugmentSlot.Chest),
                new("WGVenomGland", WGAugmentSlot.LeftArm),
            }));
            var rows = ent.System<HealthAnalyzerSystem>().BuildOrganInfo(body)!;
            HealthAnalyzerOrganInfo Row(string option) => rows.Single(row => row.Innate?.Id == option);
            Assert.That(Row("WGPlasmaLungs").Place, Is.Null);
            Assert.That(Row("WGThinBlood").Place, Is.Null);
            Assert.That(Row("WGVenomGland").Place, Is.EqualTo(WGAugmentSlot.LeftArm));
            Assert.That(rows.Count(row => row.Innate != null), Is.EqualTo(3), "The rest are the species' own.");

            var gland = ent.SpawnAttachedTo("WGOrganPheromoneGland", map.GridCoords);
            var bodies = ent.System<SharedBodySystem>();
            var torso = bodies.GetBodyChildrenOfType(body, BodyPartType.Torso).First().Id;
            Assert.That(bodies.TryCreateOrganSlot(torso, "wg_innate_musk", out _), Is.True);
            Assert.That(bodies.InsertOrgan(torso, gland, "wg_innate_musk"), Is.True);
            Assert.That(ent.System<HealthAnalyzerSystem>().BuildOrganInfo(body), Has.Count.EqualTo(rows.Count));
            ent.DeleteEntity(map.MapUid);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>The analyzer's window shows the part and the note under the organ, and nothing under an ordinary one.</summary>
    [Test]
    public async Task AnalyzerWindowTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        await client.WaitAssertion(() =>
        {
            var ent = client.EntMan;
            var lungs = ent.Spawn("WGOrganPlasmaLungs", MapCoordinates.Nullspace);
            var heart = ent.Spawn("OrganHumanHeart", MapCoordinates.Nullspace);
            var panel = new WolfmedDiagnosticPanel();
            panel.Populate(new HealthAnalyzerScannedUserMessage(null, 0f, 0f, true, false, false, false, null)
            {
                Organs = new List<HealthAnalyzerOrganInfo>
                {
                    new(ent.GetNetEntity(lungs), 10, 10, 0, "WGPlasmaLungs", WGAugmentSlot.LeftArm),
                    new(ent.GetNetEntity(heart), 10, 10, 1),
                },
            });
            var notes = Descendants(panel).OfType<Label>().Where(label => label.HasStyleClass("LabelSubText") && label.Visible).Select(label => label.Text).ToList();
            Assert.That(notes, Has.Member("In the left arm. Give plasma. Oxygen poisons them."));
            Assert.That(notes.Count(note => note is "" or null), Is.Zero);
            ent.DeleteEntity(lungs);
            ent.DeleteEntity(heart);
        });
        await pair.CleanReturnAsync();

        static IEnumerable<Control> Descendants(Control control)
        {
            return control.Children.SelectMany(child => Descendants(child).Prepend(child));
        }
    }

    /// <summary>Cold blood is no trouble in room air, slows its owner in freezing air, and a winter coat keeps the cold out.</summary>
    [TestCase(293.15f)]
    [TestCase(273.15f)]
    [TestCase(263.15f)]
    public async Task ColdBloodTest(float temperature)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        EntityUid usual = default, cold = default, coat = default;
        await server.WaitAssertion(() =>
        {
            var ent = server.EntMan;
            var air = new GasMixture(Atmospherics.CellVolume) { Temperature = temperature };
            air.SetMoles(Gas.Oxygen, Atmospherics.OxygenMolesStandard);
            air.SetMoles(Gas.Nitrogen, Atmospherics.NitrogenMolesStandard);
            ent.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, air);
            EntityCoordinates At(float x) => new(map.MapUid, new Vector2(x, 50));
            usual = Spawn(ent, "MobHuman", At(50));
            cold = Spawn(ent, "MobHuman", At(55), "WGColdBlood");
            coat = Spawn(ent, "MobHuman", At(60), "WGColdBlood");
            Assert.That(ent.System<InventorySystem>().TryEquip(coat, ent.SpawnAttachedTo("ClothingOuterWinterCoat", At(60)), "outerClothing", silent: true, force: true), Is.True);
        });
        await pair.RunSeconds(90);
        await server.WaitAssertion(() =>
        {
            var ent = server.EntMan;
            float Heat(EntityUid body) => ent.GetComponent<TemperatureComponent>(body).CurrentTemperature;
            float Speed(EntityUid body) => ent.GetComponent<TemperatureSpeedComponent>(body).CurrentSpeedModifier ?? 1f;
            TestContext.Out.WriteLine($"{temperature} K: usual {Heat(usual)} x{Speed(usual)}, cold {Heat(cold)} x{Speed(cold)}, coat {Heat(coat)} x{Speed(coat)}");
            if (temperature > 290f)
            {
                Assert.That(Speed(cold), Is.EqualTo(1f));
            }
            else
            {
                Assert.That(Speed(cold), Is.LessThan(Speed(usual)));
                Assert.That(Heat(coat), Is.GreaterThan(Heat(cold)));
            }

            ent.DeleteEntity(map.MapUid);
        });
        await pair.CleanReturnAsync();
    }
}
