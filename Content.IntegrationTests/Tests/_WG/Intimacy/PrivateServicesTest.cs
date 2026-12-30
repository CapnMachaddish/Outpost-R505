using System.Linq;
using Content.IntegrationTests.Tests._WG.Genitals;
using Content.IntegrationTests.Tests._WG.Wolfmed.Scenarios;
using Content.Server._WG.Intimacy;
using Content.Server._WG.WolfChem.Narcotics;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Body.Systems;
using Content.Server.Body.Components;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Robust.Client.UserInterface;
using Content.Server.Power.Components;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.Genitals.Components;
using Content.Shared._WG.Intimacy;
using Content.Shared._WG.MeridianTraits.Hemophage;
using Content.Shared._WG.WolfChem.Narcotics;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Stacks;
using Robust.Shared.GameObjects;
using static Content.IntegrationTests.Tests._WG.Genitals.GenitalTestHelpers;

namespace Content.IntegrationTests.Tests._WG.Intimacy;

/// <summary>Exercise live gating on a connected adult, including side effects outside the panel.</summary>
[TestFixture]
public sealed class PrivateServicesTest
{
    [Test]
    public async Task PrivateServices()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var cfg = server.CfgMan;
        var player = await GenitalConsentTestHelpers.AttachToNewBody(pair);
        var body = player.Body;
        var flags = new[]
        {
            WolfgateCVars.IntimacyEnabled, WolfgateCVars.ClimaxEnabled, WolfgateCVars.IntimacyFluids,
            WolfgateCVars.IntimacyEquipment, WolfgateCVars.AphrodisiacsEnabled,
            WolfgateCVars.UrinationEnabled, WolfgateCVars.LustVendor,
        };
        var vendor = em.System<LustVendorSystem>();
        var bladder = em.System<BladderSystem>();
        EntityUid Spawn(string id) => em.SpawnAttachedTo(id, player.Map.GridCoords);
        void Sip(bool forced)
        {
            var sip = new WGDrankEvent(body, new Solution("Water", 40), forced);
            em.EventBus.RaiseLocalEvent(body, ref sip);
        }

        try
        {
            await server.WaitPost(() =>
            {
                foreach (var flag in flags)
                    cfg.SetCVar(flag, true);
            });
            await GenitalConsentTestHelpers.SetPlayerConsent(pair, MasterToggle, "WGIntimacy", "WGIntimacyFluids");
            await server.WaitAssertion(() =>
            {
                SetMirror(em, body, penis: new GenitalOrganState { Shape = PenisHuman, Step = 1, LengthCm = 15 });
                Sip(false);
                Assert.That(em.HasComponent<WGBladderComponent>(body), Is.False);
            });
            await GenitalConsentTestHelpers.SetPlayerConsent(pair, MasterToggle, "WGIntimacy", "WGIntimacyFluids",
                "WGIntimacyGear", "WGUrination");
            await server.WaitAssertion(() =>
            {
                Sip(true);
                Assert.That(em.HasComponent<WGBladderComponent>(body), Is.False);
                Sip(false);
                Sip(false);
                var state = em.GetComponent<WGBladderComponent>(body);
                Assert.That(state.Units, Is.EqualTo(60));
                Assert.That(bladder.Release(body, body, true), Is.Zero);
                var glass = Spawn("DrinkGlass");
                var solutions = em.System<SharedSolutionContainerSystem>();
                Assert.That(solutions.TryGetSolution(glass, "drink", out var vessel, out var drink), Is.True);
                solutions.TryAddReagent(vessel!.Value, "Water", 2);
                var available = drink!.AvailableVolume.Int();
                Assert.That(bladder.Release(body, glass), Is.EqualTo(available));
                Assert.That(bladder.Release(body, glass), Is.Zero);
                Assert.That(state.Units, Is.EqualTo(60 - available));
                Assert.That(bladder.Release(body, Spawn("ToiletEmpty")), Is.EqualTo(60 - available));
                Assert.That(drink.GetTotalPrototypeQuantity("WGUrine").Int(), Is.EqualTo(available));
                cfg.SetCVar(WolfgateCVars.UrinationEnabled, false);
                Assert.That(em.HasComponent<WGBladderComponent>(body), Is.False);
                Assert.That(drink.Volume.Int(), Is.EqualTo(2));
                Sip(false);
                Assert.That(em.HasComponent<WGBladderComponent>(body), Is.False);
                cfg.SetCVar(WolfgateCVars.UrinationEnabled, true);
                Sip(false);

                var machine = Spawn("VendingMachineBooze");
                em.System<SharedPowerReceiverSystem>().SetNeedsPower(machine, false);
                em.GetComponent<ApcPowerReceiverComponent>(machine).Powered = true;
                var hands = em.System<SharedHandsSystem>();
                var cash = Spawn("SpaceCash100000");
                Assert.That(hands.TryPickupAnyHand(body, cash), Is.True);
                var stack = em.GetComponent<StackComponent>(cash);
                var terminal = Spawn("WGLustVendor");
                em.System<SharedPowerReceiverSystem>().SetNeedsPower(terminal, false);
                em.GetComponent<ApcPowerReceiverComponent>(terminal).Powered = true;
                Assert.That(vendor.Access(body, terminal), Is.True);
                Assert.That(vendor.Buy(body, terminal, "WGLustVendorFlatpack"), Is.False);
                Assert.That(vendor.Buy(body, machine, "WGSunbrightTablet"), Is.False);
                Assert.That(vendor.Buy(body, machine, "SpaceCash100000"), Is.False);
                Assert.That(vendor.Buy(body, machine, "WGInteractionRoller"), Is.True);
                Assert.That(stack.Count, Is.EqualTo(99875));
                var roller = hands.EnumerateHeld(body).Single(item => em.HasComponent<WGInteractionGearComponent>(item));
                var gear = em.System<InteractionGearSystem>();
                Assert.That(gear.GearMatches(body, body, InteractionGear.Roller), Is.True);
                cfg.SetCVar(WolfgateCVars.LustVendor, false);
                Assert.That(vendor.Buy(body, machine, "WGInteractionWand"), Is.False);
                Assert.That(em.IsQueuedForDeletion(terminal), Is.True);
                cfg.SetCVar(WolfgateCVars.LustVendor, true);
                cfg.SetCVar(WolfgateCVars.NsfwEnabled, false);
                Assert.That(vendor.Access(body, machine), Is.False);
                Assert.That(em.IsQueuedForDeletion(roller), Is.True);
                Assert.That(em.HasComponent<WGBladderComponent>(body), Is.False);
                Assert.That(stack.Count, Is.EqualTo(99875));
            });
        }
        finally
        {
            await server.WaitPost(() =>
            {
                foreach (var flag in flags)
                    cfg.SetCVar(flag, false);
                cfg.SetCVar(WolfgateCVars.NsfwEnabled, true);
            });
        }
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task StandaloneAndTablet()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var cfg = server.CfgMan;
        var player = await GenitalConsentTestHelpers.AttachToNewBody(pair);
        var body = player.Body;
        var ui = pair.Client.ResolveDependency<IUserInterfaceManager>();
        bool Open(string name) => ui.WindowRoot.Children.Any(c => c.Name == name);
        var flags = new[] { WolfgateCVars.IntimacyEnabled, WolfgateCVars.LustVendor, WolfgateCVars.AphrodisiacsEnabled };
        try
        {
            await server.WaitPost(() =>
            {
                foreach (var flag in flags)
                    cfg.SetCVar(flag, true);
            });
            await GenitalConsentTestHelpers.SetPlayerConsent(pair, MasterToggle, "WGIntimacy", "WGAphrodisiacs");
            await server.WaitAssertion(() =>
            {
                SetMirror(em, body, penis: new GenitalOrganState { Shape = PenisHuman, Step = 1, LengthCm = 15 });
                em.System<AtmosphereSystem>().SetMapAtmosphere(player.Map.MapUid, false, WolfmedScenario.Air());
                var machine = em.SpawnAttachedTo("WGLustVendor", player.Map.GridCoords);
                em.System<SharedPowerReceiverSystem>().SetNeedsPower(machine, false);
                em.GetComponent<ApcPowerReceiverComponent>(machine).Powered = true;
                var activate = new ActivateInWorldEvent(body, machine, true);
                em.EventBus.RaiseLocalEvent(machine, activate);
                Assert.That(activate.Handled, Is.True);
                var cash = em.SpawnAttachedTo("SpaceCash100000", player.Map.GridCoords);
                var hands = em.System<SharedHandsSystem>();
                Assert.That(hands.TryPickupAnyHand(body, cash), Is.True);
                Assert.That(em.System<LustVendorSystem>().Buy(body, machine, "WGSunbrightTablet"), Is.True);
                var tablet = hands.EnumerateHeld(body).Single(item => em.HasComponent<WGPrivateDoseComponent>(item));
                em.EventBus.RaiseLocalEvent(tablet, new UseInHandEvent(body));
                Assert.That(em.System<InteractionDrinkSystem>().Sensitivity(body), Is.EqualTo(100));
            });
            await GenitalConsentTestHelpers.WaitFor(pair,
                () => Open("LustVendorWindow"), "catalogue");
            await pair.RunTicksSync(server.Timing.TickRate * 25);
            await server.WaitAssertion(() => Assert.That(em.System<InteractionDrinkSystem>().Sensitivity(body), Is.GreaterThan(100)));
            await server.WaitPost(() => cfg.SetCVar(WolfgateCVars.NsfwEnabled, false));
            await GenitalConsentTestHelpers.WaitFor(pair,
                () => !Open("LustVendorWindow"), "master switch closed private UI");
            await server.WaitAssertion(() => Assert.That(em.System<InteractionDrinkSystem>().Sensitivity(body), Is.EqualTo(100)));
        }
        finally
        {
            await server.WaitPost(() =>
            {
                foreach (var flag in flags)
                    cfg.SetCVar(flag, false);
                cfg.SetCVar(WolfgateCVars.NsfwEnabled, true);
            });
        }
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task BloodAlcoholAndPrivateTiers()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            var profile = server.ProtoMan.Index(AphrodisiacView.Profile);
            Assert.That(new[] { 0f, 1f, 4f, 8f }.Select(profile.TierAt), Is.EqualTo(new[] { -1, 0, 1, 2 }));
            var sys = server.System<WGIntoxicationSystem>();
            Assert.That(sys.DosesInBlood("WGRoseglow", AphrodisiacView.Profile), Is.False);
            Assert.That(sys.DosesInBlood("Ethanol", "WGBarAlcohol"), Is.True);
            var mob = server.EntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var blood = server.System<BloodstreamSystem>();
            Assert.That(blood.TryAddToChemicals(mob, new Solution("Ethanol", 10)), Is.True);
            var high = server.EntMan.EnsureComponent<WGIntoxicationComponent>(mob);
            sys.Tick(31);
            Assert.That(sys.GetLevel(mob, "WGBarAlcohol"), Is.EqualTo(10));
            Assert.That(sys.GetSpeed(high), Is.EqualTo(0.9f).Within(0.01));
            Assert.That(high.TimeAbove.ContainsKey("WGBarAlcohol"), Is.True);
            var solutions = server.System<SharedSolutionContainerSystem>();
            Assert.That(solutions.TryGetSolution(mob, BloodstreamComponent.DefaultChemicalsSolutionName,
                out var vessel, out _), Is.True);
            solutions.RemoveAllSolution(vessel!.Value);
            sys.Tick(1);
            Assert.That(high.Crashes.ContainsKey("WGBarAlcohol"), Is.True);
            Assert.That(sys.GetSpeed(high), Is.EqualTo(0.94f).Within(0.01));
        });
        await pair.CleanReturnAsync();
    }
}
