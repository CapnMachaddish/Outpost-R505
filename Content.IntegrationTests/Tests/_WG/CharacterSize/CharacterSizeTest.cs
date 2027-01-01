using System;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server._WG.Activity;
using Content.Server._WG.CharacterSize;
using Content.Server.Body.Components;
using Content.Server.Body.Systems;
using Content.Server.Carrying;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Buckle;
using Content.Shared.Buckle.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Server.Temperature.Systems;
using Content.Shared._CE.ZLevels.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Slippery;
using Content.Shared.Sprite;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.CharacterSize;
using Content.Shared._WG.RMCCore.Storage;
using Content.Shared._WG.Wolfmed.Body;
using Content.Shared.Humanoid;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Movement.Systems;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Preferences;
using Content.Shared.Standing;
using Content.Shared.Stunnable;
using Content.Shared.Verbs;
using Robust.Client.GameObjects;
using Robust.Shared.Audio;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;

namespace Content.IntegrationTests.Tests._WG.CharacterSize;

/// <summary>Ordinary characters, copied bodies and restored profiles use the same fitted measurements.</summary>
public sealed class CharacterSizeTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    [Test]
    public async Task RandomSpawnerCanLoadBeforeBodyInitialization()
    {
        await Server.WaitAssertion(() =>
        {
            var profile = HumanoidCharacterProfile.DefaultWithSpecies("Human");
            var mob = SEntMan.CreateEntityUninitialized("MobHuman", SEntMan.GetCoordinates(TargetCoords));
            SEntMan.System<SharedHumanoidAppearanceSystem>().LoadProfile(mob,
                profile.WithCharacterAppearance(profile.Appearance.WithWidth(1.05f)));
            SEntMan.InitializeAndStartEntity(mob);
            var appearance = SEntMan.GetComponent<HumanoidAppearanceComponent>(mob);
            Assert.That(SEntMan.System<BodyRigShapeSystem>().Metrics(mob),
                Is.EqualTo(BodyMeasurements.Standard.Scale(appearance.Width, appearance.Height)));
        });
    }

    [Test]
    public async Task ShrinkingPreservesStomachContents()
    {
        await Server.WaitAssertion(() =>
        {
            var bodies = SEntMan.System<SharedBodySystem>();
            Assert.That(bodies.TryGetBodyOrganEntityComps<StomachComponent>(SPlayer, out var organs), Is.True);
            var stomach = organs!.First().Owner;
            var solutions = SEntMan.System<SharedSolutionContainerSystem>();
            Assert.That(solutions.TryGetSolution(stomach, StomachSystem.DefaultSolutionName, out var solution, out var contents), Is.True);
            var original = contents!.MaxVolume;
            var profile = HumanoidCharacterProfile.DefaultWithSpecies("Human");
            void Resize(float scale) => SEntMan.System<SharedHumanoidAppearanceSystem>().LoadProfile(SPlayer,
                profile.WithCharacterAppearance(profile.Appearance.WithWidth(scale).WithHeight(scale)));

            Resize(2f);
            Resize(2f);
            var full = original * 1.2f;
            Assert.That(contents.MaxVolume, Is.EqualTo(full));
            solutions.TryAddReagent(solution!.Value, "Water", full);
            Resize(0.8f);
            Assert.That(contents.Volume, Is.EqualTo(full));
            Assert.That(contents.MaxVolume, Is.EqualTo(full));
            solutions.RemoveAllSolution(solution.Value);
            Assert.That(contents.MaxVolume, Is.EqualTo(original), "A small body keeps its species' stomach.");
            Resize(1f);
            Assert.That(contents.MaxVolume, Is.EqualTo(original));
        });
    }

    [Test]
    public async Task ProfileScalingDoesNotStack()
    {
        var expected = BodyMeasurements.Standard.Scale(1.2f, 1.2f);
        var original = 0f;
        var capacity = 0f;
        var heat = 0f;
        await Server.WaitAssertion(() =>
        {
            var profile = HumanoidCharacterProfile.DefaultWithSpecies("Human");
            var large = profile.WithCharacterAppearance(profile.Appearance.WithWidth(1.2f).WithHeight(1.2f));
            var system = SEntMan.System<SharedHumanoidAppearanceSystem>();
            system.LoadProfile(SPlayer, profile);
            Assert.That(SEntMan.HasComponent<WGActivityComponent>(SPlayer), Is.True);
            var physics = SEntMan.GetComponent<PhysicsComponent>(SPlayer);
            original = physics.FixturesMass;
            var stamina = SEntMan.GetComponent<StaminaComponent>(SPlayer);
            stamina.CritThreshold *= 1.2f;
            capacity = stamina.CritThreshold;
            var temperature = SEntMan.System<TemperatureSystem>();
            heat = temperature.GetHeatCapacity(SPlayer);
            system.LoadProfile(SPlayer, large);
            system.LoadProfile(SPlayer, large);
            Assert.That(physics.FixturesMass, Is.EqualTo(original * expected.Mass).Within(0.01f));
            Assert.That(stamina.CritThreshold, Is.EqualTo(capacity * expected.Stamina).Within(0.001f));
            Assert.That(temperature.GetHeatCapacity(SPlayer), Is.EqualTo(heat * expected.Mass).Within(0.01).Percent);
            var copy = SEntMan.SpawnAttachedTo("MobHuman", SEntMan.GetCoordinates(TargetCoords));
            system.CloneAppearance(SPlayer, copy);
            Assert.That(SEntMan.System<BodyRigShapeSystem>().Metrics(copy), Is.EqualTo(expected));
        });

        await RunTicks(10);
        await Client.WaitAssertion(() =>
        {
            Assert.That(CEntMan.System<BodyRigShapeSystem>().Metrics(CPlayer), Is.EqualTo(expected));
            Assert.That(CEntMan.GetComponent<StaminaComponent>(CPlayer).CritThreshold,
                Is.EqualTo(capacity * expected.Stamina).Within(0.001f));
        });
        await Server.WaitAssertion(() =>
        {
            SEntMan.System<SharedHumanoidAppearanceSystem>().LoadProfile(SPlayer, HumanoidCharacterProfile.DefaultWithSpecies("Human"));
            Assert.That(SEntMan.GetComponent<PhysicsComponent>(SPlayer).FixturesMass, Is.EqualTo(original).Within(0.01f));
            Assert.That(SEntMan.HasComponent<BodyRigShapeComponent>(SPlayer), Is.False);
            Assert.That(SEntMan.GetComponent<StaminaComponent>(SPlayer).CritThreshold, Is.EqualTo(capacity).Within(0.001f));
            Assert.That(SEntMan.System<TemperatureSystem>().GetHeatCapacity(SPlayer), Is.EqualTo(heat).Within(0.01).Percent);
        });
    }

    [Test]
    public async Task SpriteAndPhysicsRespectTheSameFrameLimit()
    {
        await Server.WaitAssertion(() =>
        {
            var profile = HumanoidCharacterProfile.DefaultWithSpecies("Human");
            var large = profile.WithCharacterAppearance(profile.Appearance.WithHeight(2f).WithWidth(2f));
            SEntMan.System<SharedHumanoidAppearanceSystem>().LoadProfile(SPlayer, large);
        });
        await RunTicks(10);
        await Client.WaitAssertion(() =>
        {
            Assert.That(CEntMan.GetComponent<SpriteComponent>(CPlayer).Scale, Is.EqualTo(new Vector2(2f)));
            Assert.That(CEntMan.System<BodyRigShapeSystem>().Metrics(CPlayer).Area, Is.EqualTo(4f));
        });

        await Server.WaitAssertion(() =>
        {
            var rig = new BodyRigData { Canvas = 64, Measurements = BodyMeasurements.Standard };
            var system = SEntMan.System<CharacterSizeSystem>();
            system.Fit(SPlayer, rig);
            Assert.That(SEntMan.GetComponent<HumanoidAppearanceComponent>(SPlayer).Height, Is.EqualTo(2f));
            Assert.That(SEntMan.System<BodyRigShapeSystem>().Metrics(SPlayer).Area, Is.EqualTo(4f));

            rig.Measurements = BodyMeasurements.Standard with { Frame = new CharacterFrame(64, 64) };
            system.Fit(SPlayer, rig);
        });
        await RunTicks(10);
        await Client.WaitAssertion(() =>
        {
            // Art that fills the canvas still reaches the 120% that every body had before.
            Assert.That(CEntMan.GetComponent<SpriteComponent>(CPlayer).Scale, Is.EqualTo(new Vector2(CharacterScale.Guaranteed)));
            Assert.That(CEntMan.System<BodyRigShapeSystem>().Metrics(CPlayer),
                Is.EqualTo(BodyMeasurements.Standard.Scale((CharacterScale.Guaranteed, CharacterScale.Guaranteed))));
        });
    }

    [Test]
    public async Task LargeBodyKeepsFootwearAndCargoModifiers()
    {
        await Server.WaitAssertion(() =>
        {
            var system = SEntMan.System<SharedCharacterSizeSystem>();
            var suit = SEntMan.SpawnAttachedTo("ClothingOuterHardsuitBasic", SEntMan.GetCoordinates(TargetCoords));
            var ordinary = AudioParams.Default.WithVolume(-10f).WithPitchScale(1.2f);
            Assert.That(system.Footstep(SPlayer, ordinary), Is.EqualTo(ordinary));

            var profile = HumanoidCharacterProfile.DefaultWithSpecies("Human");
            SEntMan.System<SharedHumanoidAppearanceSystem>().LoadProfile(SPlayer,
                profile.WithCharacterAppearance(profile.Appearance.WithWidth(1.2f).WithHeight(1.2f)));
            var cargo = system.Drag(SPlayer, suit, 0.6f, 0.95f);
            Assert.That(cargo.Walk, Is.InRange(0.61f, 1f));
            Assert.That(cargo.Sprint, Is.InRange(0.96f, 1f));
            Assert.That(system.Drag(SPlayer, suit, 0f, 1f), Is.EqualTo((0f, 1f)));
            var step = system.Footstep(SPlayer, ordinary);
            Assert.That(step.Volume, Is.InRange(-9.99f, -1f));
            Assert.That(step.Pitch, Is.LessThan(ordinary.Pitch));
            Assert.That(step.MaxDistance, Is.GreaterThan(ordinary.MaxDistance));
        });
    }

    [Test]
    public async Task ResettingSizeRestoresSpeciesScale()
    {
        await Server.WaitAssertion(() =>
        {
            var profile = HumanoidCharacterProfile.DefaultWithSpecies("Human");
            var humanoid = SEntMan.System<SharedHumanoidAppearanceSystem>();
            humanoid.LoadProfile(SPlayer, profile.WithCharacterAppearance(profile.Appearance.WithHeight(0.8f).WithWidth(0.8f)));
            Assert.That(SEntMan.HasComponent<ScaleVisualsComponent>(SPlayer), Is.True);
            humanoid.LoadProfile(SPlayer, profile);
            Assert.That(SEntMan.HasComponent<ScaleVisualsComponent>(SPlayer), Is.False,
                "Back at 100%, the sprite returns to its species' own scale.");
        });
    }

    [Test]
    public async Task LightSpeciesHandleBodiesBySize()
    {
        await Server.WaitAssertion(() =>
        {
            var sizes = SEntMan.System<SharedCharacterSizeSystem>();
            var coords = SEntMan.GetCoordinates(TargetCoords);
            var harpy = SEntMan.SpawnAttachedTo("MobHarpy", coords);
            var rodent = SEntMan.SpawnAttachedTo("MobRodentia", coords);
            Assert.That(SEntMan.GetComponent<PhysicsComponent>(harpy).Mass,
                Is.LessThan(SEntMan.GetComponent<PhysicsComponent>(SPlayer).Mass / 2f), "A harpy is light for its species.");
            Assert.Multiple(() =>
            {
                Assert.That(sizes.LoadRatio(harpy, SPlayer), Is.EqualTo(1f), "Species weight doesn't slow a drag.");
                Assert.That(sizes.LoadRatio(SPlayer, harpy), Is.EqualTo(1f));
                Assert.That(sizes.LoadRatio(rodent, harpy), Is.EqualTo(1f));
            });

            var profile = HumanoidCharacterProfile.DefaultWithSpecies("Human");
            SEntMan.System<SharedHumanoidAppearanceSystem>().LoadProfile(SPlayer,
                profile.WithCharacterAppearance(profile.Appearance.WithHeight(2f).WithWidth(2f)));
            var large = SEntMan.System<BodyRigShapeSystem>().Metrics(SPlayer).Bodyweight;
            Assert.That(sizes.LoadRatio(harpy, SPlayer), Is.EqualTo(large).Within(0.001f), "Size still counts.");
            Assert.That(sizes.LoadRatio(SPlayer, harpy), Is.EqualTo(0.5f), "A light load is no faster than half.");
        });
    }

    [Test]
    public async Task MomentumAffectsCargoAndSelfOnly()
    {
        await Server.WaitAssertion(() =>
        {
            var profile = HumanoidCharacterProfile.DefaultWithSpecies("Human");
            SEntMan.System<SharedHumanoidAppearanceSystem>().LoadProfile(SPlayer,
                profile.WithCharacterAppearance(profile.Appearance.WithHeight(2f).WithWidth(2f)));
            var sizes = SEntMan.System<SharedCharacterSizeSystem>();
            var coords = SEntMan.GetCoordinates(TargetCoords);
            var other = SEntMan.SpawnAttachedTo("MobHuman", coords);
            var crate = SEntMan.SpawnAttachedTo("CrateGeneric", coords);
            Assert.That(sizes.ObjectPush(SPlayer, crate), Is.EqualTo(1.2f));
            Assert.That(sizes.ObjectPush(SPlayer, other), Is.EqualTo(1f));

            var fall = new CEZFallingDamageCalculateEvent(SPlayer, 5f) { DamageMultiplier = 0.5f };
            SEntMan.EventBus.RaiseLocalEvent(SPlayer, fall);
            Assert.That(fall.DamageMultiplier, Is.EqualTo(0.6f).Within(0.001f));
            Assert.That(fall.StunMultiplier, Is.EqualTo(1f));
            var landedOn = new CEZFallingDamageCalculateEvent(other, 5f);
            SEntMan.EventBus.RaiseLocalEvent(SPlayer, landedOn);
            Assert.That(landedOn.DamageMultiplier, Is.EqualTo(1f));

            var peel = SEntMan.SpawnAttachedTo("TrashBananaPeel", coords);
            var surface = SEntMan.GetComponent<SlipperyComponent>(peel);
            var launch = surface.SlipData.LaunchForwardsMultiplier;
            SEntMan.System<SharedPhysicsSystem>().SetLinearVelocity(SPlayer, Vector2.UnitX);
            SEntMan.System<SlipperySystem>().TrySlip(peel, surface, SPlayer, false);
            var speed = SEntMan.GetComponent<PhysicsComponent>(SPlayer).LinearVelocity.X;
            Assert.That(speed, Is.EqualTo(launch * 1.1f).Within(0.001f));
            Assert.That(surface.SlipData.LaunchForwardsMultiplier, Is.EqualTo(launch));
        });
    }

    [Test]
    public async Task OversizedStorageAndMedicalAccess()
    {
        await Server.WaitAssertion(() =>
        {
            var shape = SEntMan.EnsureComponent<BodyRigShapeComponent>(SPlayer);
            SEntMan.System<BodyRigShapeSystem>().SetSize((SPlayer, shape), new CharacterSizeMetrics(3, 3, 2, 1.5f));
            var coords = SEntMan.GetCoordinates(TargetCoords);
            foreach (var id in new[] { "ClosetSteelBase", "WGOversizedLocker" })
            {
                var attempt = new RMCInsertIntoEntityStorageAttemptEvent(SEntMan.SpawnAttachedTo(id, coords));
                SEntMan.EventBus.RaiseLocalEvent(SPlayer, ref attempt);
                Assert.That(attempt.Cancelled, Is.EqualTo(id == "ClosetSteelBase"), id);
            }

            SEntMan.System<MobStateSystem>().ChangeMobState(SPlayer, MobState.Dead);
            foreach (var id in new[] { "ClosetSteelBase", "CrateFreezer" })
            {
                var attempt = new RMCInsertIntoEntityStorageAttemptEvent(SEntMan.SpawnAttachedTo(id, coords));
                SEntMan.EventBus.RaiseLocalEvent(SPlayer, ref attempt);
                Assert.That(attempt.Cancelled, Is.False, $"A large corpse was refused by {id}.");
            }
        });
    }

    [Test]
    public async Task LargeBodyIsTougherAndGrowsBackOnReset()
    {
        await Server.WaitAssertion(() =>
        {
            var arm = SEntMan.System<SharedBodySystem>().GetBodyChildren(SPlayer)
                .First(part => part.Component.PartType == BodyPartType.Arm).Id;
            var limb = SEntMan.GetComponent<WolfmedBodyPartComponent>(arm);
            var blood = SEntMan.GetComponent<BloodstreamComponent>(SPlayer);
            var bloodstream = SEntMan.System<BloodstreamSystem>();
            var limbMax = limb.MaxDamage;
            var bloodMax = blood.BloodMaxVolume;
            var level = bloodstream.GetBloodLevelPercentage(SPlayer, blood);

            var profile = HumanoidCharacterProfile.DefaultWithSpecies("Human");
            var system = SEntMan.System<SharedHumanoidAppearanceSystem>();
            system.LoadProfile(SPlayer, profile.WithCharacterAppearance(profile.Appearance.WithHeight(2f).WithWidth(2f)));
            var toughness = SEntMan.System<BodyRigShapeSystem>().Toughness(SPlayer);
            Assert.That(toughness, Is.EqualTo(1.2571f).Within(0.001f));
            var grown = blood.BloodMaxVolume;
            Assert.That(grown.Float(), Is.EqualTo(bloodMax.Float() * toughness).Within(0.1f));
            Assert.That(bloodstream.GetBloodLevelPercentage(SPlayer, blood), Is.EqualTo(level).Within(0.01f));
            Assert.That(limb.MaxDamage.Float(), Is.EqualTo(limbMax.Float() * toughness).Within(0.1f));

            system.LoadProfile(SPlayer, profile);
            Assert.That(SEntMan.System<BodyRigShapeSystem>().Toughness(SPlayer), Is.EqualTo(1f));
            Assert.That(blood.BloodMaxVolume, Is.EqualTo(bloodMax));
            Assert.That(limb.MaxDamage.Float(), Is.EqualTo(limbMax.Float()).Within(0.1f));
        });
    }

    [Test]
    public async Task LargeBodyKeepsItsPaceUntilHungry()
    {
        await Server.WaitAssertion(() =>
        {
            var movement = SEntMan.System<MovementSpeedModifierSystem>();
            movement.RefreshMovementSpeedModifiers(SPlayer);
            var usual = SEntMan.GetComponent<MovementSpeedModifierComponent>(SPlayer).CurrentSprintSpeed;
            var profile = HumanoidCharacterProfile.DefaultWithSpecies("Human");
            SEntMan.System<SharedHumanoidAppearanceSystem>().LoadProfile(SPlayer,
                profile.WithCharacterAppearance(profile.Appearance.WithHeight(2f).WithWidth(2f)));
            movement.RefreshMovementSpeedModifiers(SPlayer);
            var fed = SEntMan.GetComponent<MovementSpeedModifierComponent>(SPlayer).CurrentSprintSpeed;
            Assert.That(fed, Is.EqualTo(usual).Within(0.01f), "A large body is never slower for its size alone.");
            // Same tick, so the test map's cold and vacuum can't add their own slowdowns.
            var hunger = SEntMan.GetComponent<HungerComponent>(SPlayer);
            SEntMan.System<HungerSystem>().SetHunger(SPlayer, hunger.Thresholds[HungerThreshold.Peckish] - 1f, hunger);
            Assert.That(hunger.CurrentThreshold, Is.EqualTo(HungerThreshold.Peckish));
            var speed = SEntMan.GetComponent<MovementSpeedModifierComponent>(SPlayer).CurrentSprintSpeed;
            Assert.That(speed, Is.EqualTo(fed * 0.9f).Within(0.01f));
        });
    }
}

/// <summary>Two rescuers can share a lift, but cannot leave a patient suspended.</summary>
[TestFixture]
public sealed class AssistedCharacterSizeTest
{
    [TestCase(false)]
    [TestCase(true)]
    public async Task RideRequiresCurrentConsentAndEndsOnFall(bool riderKnockedDown)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid carrier = default;
        EntityUid rider = default;
        Action Select(EntityUid target, EntityUid user, string key) => server.System<SharedVerbSystem>()
            .GetLocalVerbs(target, user, typeof(AlternativeVerb)).Single(v => v.Text == Loc.GetString(key)).Act!;

        await server.WaitAssertion(() =>
        {
            carrier = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            rider = entities.SpawnAttachedTo("MobHuman", map.GridCoords.Offset(new Vector2(0.5f, 0)));
            var other = entities.SpawnAttachedTo("MobHuman", map.GridCoords.Offset(new Vector2(0, 0.5f)));
            var profile = HumanoidCharacterProfile.DefaultWithSpecies("Human");
            server.System<SharedHumanoidAppearanceSystem>().LoadProfile(carrier,
                profile.WithCharacterAppearance(profile.Appearance.WithWidth(2f).WithHeight(2f)));
            Select(rider, carrier, "wg-size-ride-offer")();
            Assert.That(entities.HasComponent<StrapComponent>(carrier), Is.False);
            Assert.That(server.System<SharedVerbSystem>().GetLocalVerbs(carrier, other, typeof(AlternativeVerb))
                .Any(v => v.Text == Loc.GetString("wg-size-ride-accept")), Is.False);
            var stale = Select(carrier, rider, "wg-size-ride-accept");
            Select(carrier, carrier, "wg-size-ride-cancel")();
            Select(rider, carrier, "wg-size-ride-offer")();
            stale();
            Assert.That(server.System<SharedBuckleSystem>().IsBuckled(rider), Is.False);
            Select(carrier, rider, "wg-size-ride-accept")();
        });
        await pair.RunSeconds(0.2f);
        await server.WaitAssertion(() =>
        {
            Assert.That(server.System<SharedBuckleSystem>().IsBuckled(rider), Is.True);
            Select(carrier, rider, "wg-size-ride-end")();
            Assert.That(server.System<SharedBuckleSystem>().IsBuckled(rider), Is.False);
        });
        await pair.RunSeconds(0.2f);
        await server.WaitAssertion(() =>
        {
            Assert.That(entities.HasComponent<StrapComponent>(carrier), Is.False);
            Select(rider, carrier, "wg-size-ride-offer")();
            Select(carrier, rider, "wg-size-ride-accept")();
            Assert.That(server.System<SharedBuckleSystem>().IsBuckled(rider), Is.True);
            if (riderKnockedDown)
                server.System<SharedStunSystem>().TryKnockdown(rider, TimeSpan.FromSeconds(2), true);
            else
                server.System<StandingStateSystem>().Down(carrier);
        });
        await pair.RunSeconds(0.2f);
        await server.WaitAssertion(() =>
        {
            Assert.That(server.System<SharedBuckleSystem>().IsBuckled(rider), Is.False);
            Assert.That(entities.HasComponent<WGShoulderRideComponent>(carrier), Is.False);
            Assert.That(entities.HasComponent<StrapComponent>(carrier), Is.False);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>A one-handed carry leaves a hand free, but a second pickup started before the first ends must not strand a patient.</summary>
    [Test]
    public async Task LargeCarrierTakesOnePatient()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid carrier = default;
        var patients = new EntityUid[2];
        await server.WaitAssertion(() =>
        {
            carrier = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            var profile = HumanoidCharacterProfile.DefaultWithSpecies("Human");
            server.System<SharedHumanoidAppearanceSystem>().LoadProfile(carrier,
                profile.WithCharacterAppearance(profile.Appearance.WithWidth(2f).WithHeight(2f)));
            for (var i = 0; i < patients.Length; i++)
            {
                patients[i] = entities.SpawnAttachedTo("MobHuman", map.GridCoords.Offset(new Vector2(0.3f * (i + 1), 0)));
            }

            Assert.That(entities.GetComponent<PhysicsComponent>(carrier).Mass,
                Is.GreaterThan(CharacterSizeMetrics.OneHandCarry * entities.GetComponent<PhysicsComponent>(patients[0]).Mass));
            foreach (var patient in patients)
            {
                server.System<SharedVerbSystem>().GetLocalVerbs(patient, carrier, typeof(AlternativeVerb))
                    .Single(v => v.Text == Loc.GetString("carry-verb")).Act!.Invoke();
            }
        });

        await pair.RunSeconds(7);
        await server.WaitAssertion(() =>
        {
            var held = patients.Where(entities.HasComponent<BeingCarriedComponent>).ToArray();
            Assert.That(held, Has.Length.EqualTo(1));
            Assert.That(entities.GetComponent<CarryingComponent>(carrier).Carried, Is.EqualTo(held[0]));
            server.System<CarryingSystem>().DropCarried(carrier, held[0]);
            Assert.That(patients.Where(entities.HasComponent<BeingCarriedComponent>), Is.Empty);
            Assert.That(entities.HasComponent<CarryingComponent>(carrier), Is.False);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Letting go of someone dragged with the free hand leaves the carried person carried, not stuck (report 2560).</summary>
    [Test]
    public async Task ReleasingDraggedPersonKeepsCarriedOne()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var carrier = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            var profile = HumanoidCharacterProfile.DefaultWithSpecies("Human");
            server.System<SharedHumanoidAppearanceSystem>().LoadProfile(carrier,
                profile.WithCharacterAppearance(profile.Appearance.WithWidth(2f).WithHeight(2f)));
            var carried = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            var dragged = entities.SpawnAttachedTo("MobHuman", map.GridCoords);

            var carrying = server.System<CarryingSystem>();
            var pulling = server.System<PullingSystem>();
            Assert.That(carrying.TryCarry(carrier, carried));
            Assert.That(pulling.TryStartPull(carrier, dragged), "The free hand should drag the second person.");
            Assert.That(pulling.TryStopPull(dragged, entities.GetComponent<PullableComponent>(dragged)));

            Assert.That(entities.TryGetComponent<CarryingComponent>(carrier, out var state), "Letting go of one person ended the carry of the other.");
            Assert.That(state!.Carried, Is.EqualTo(carried));

            carrying.DropCarried(carrier, carried);
            Assert.That(entities.HasComponent<BeingCarriedComponent>(carried), Is.False);
            Assert.That(entities.GetComponent<TransformComponent>(carried).ParentUid, Is.Not.EqualTo(carrier));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AssistedLiftEndsWhenHelperLeaves()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid helper = default;
        EntityUid patient = default;
        await server.WaitAssertion(() =>
        {
            var carrier = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            patient = entities.SpawnAttachedTo("MobHuman", map.GridCoords.Offset(new Vector2(0.5f, 0)));
            helper = entities.SpawnAttachedTo("MobHuman", map.GridCoords.Offset(new Vector2(0, 0.5f)));
            var profile = HumanoidCharacterProfile.DefaultWithSpecies("Human");
            var profiles = server.System<SharedHumanoidAppearanceSystem>();
            profiles.LoadProfile(carrier, profile.WithCharacterAppearance(profile.Appearance.WithWidth(0.8f).WithHeight(0.8f)));
            profiles.LoadProfile(patient, profile.WithCharacterAppearance(profile.Appearance.WithWidth(1.2f).WithHeight(1.2f)));
            var rig = new BodyRigData();
            var pixels = new byte[BodyRigRules.SheetBytes(32)];
            System.Array.Fill(pixels, (byte) 255);
            rig.Parts.Add(new BodyRigPart { Kind = BodyRigKind.Torso, Pixels = pixels });
            server.System<Content.Server._WG.CharacterSize.CharacterSizeSystem>().Fit(patient, rig);
            Assert.That(entities.GetComponent<PhysicsComponent>(patient).Mass,
                Is.GreaterThan(2 * entities.GetComponent<PhysicsComponent>(carrier).Mass));
            server.System<StandingStateSystem>().Down(patient);
            var verbs = server.System<SharedVerbSystem>();
            var assist = verbs.GetLocalVerbs(patient, helper, typeof(AlternativeVerb))
                .Single(v => v.Text == Loc.GetString("wg-size-assist"));
            assist.Act!.Invoke();
            Assert.That(entities.GetComponent<WGCarryAssistComponent>(patient).Helper, Is.EqualTo(helper));
            var carry = verbs.GetLocalVerbs(patient, carrier, typeof(AlternativeVerb))
                .Single(v => v.Text == Loc.GetString("carry-verb"));
            carry.Act!.Invoke();
        });

        await pair.RunSeconds(7);
        await server.WaitAssertion(() =>
        {
            Assert.That(entities.HasComponent<BeingCarriedComponent>(patient), Is.True);
            entities.DeleteEntity(helper);
        });
        await pair.RunSeconds(0.2f);
        await server.WaitAssertion(() =>
        {
            Assert.That(entities.HasComponent<BeingCarriedComponent>(patient), Is.False);
            Assert.That(entities.HasComponent<WGCarryAssistComponent>(patient), Is.False);
        });
        await pair.CleanReturnAsync();
    }
}
