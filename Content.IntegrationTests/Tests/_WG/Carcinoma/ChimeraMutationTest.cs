#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Content.Client.Lobby;
using Content.IntegrationTests.Tests._WG.Numob;
using Content.Server._WG.Augments;
using Content.Server._WG.BioAugments;
using Content.Server._WG.Carcinoma;
using Content.Server.Database;
using Content.Server.Power.Components;
using Content.Server.Preferences.Managers;
using Content.Shared._WG.BioAugments;
using Content.Shared._WG.MeleeCombat;
using Content.Server.Speech.Components;
using Content.Shared._WG.RMCCore.Stun;
using Content.Shared.Actions;
using Content.Shared.Audio;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.Eye.Blinding.Components;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Tag;
using Content.Shared.Inventory;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Preferences;
using Content.Shared.StatusEffectNew;
using Content.Shared.Weapons.Melee;
using Content.Shared.Wieldable;
using Content.Shared.Wieldable.Components;
using Robust.Client.State;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Spawners;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.Carcinoma;

/// <summary>Exercise Chimera resource transfers, mixed purchases and live genetic effects.</summary>
[TestFixture]
public sealed class ChimeraMutationTest
{
    private const string Mantle = "WGChimeraMantle";
    private const string Marrow = "WGChimeraMarrow";
    private const string Carapace = "WGChimeraCarapace";

    /// <summary>Harvest an early draw straight into an empty hand and bank it at a powered ATM.</summary>
    [Test]
    public async Task BankHarvestedBladder()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var prefs = server.ResolveDependency<IServerPreferencesManager>();
        var user = pair.Player!.UserId;
        var map = await pair.CreateTestMap();
        var profile = HumanoidCharacterProfile.DefaultWithSpecies("Human").WithBioAugments("", 0, 0);
        Task save = default!;
        await server.WaitPost(() => save = prefs.SetProfile(user, 0, profile));
        await save;
        await server.WaitAssertion(() =>
        {
            NumobTestKit.Floor(pair, map, 26, 26, gravity: true);
            var at = NumobTestKit.Tile(map, 13, 13);
            var mob = em.SpawnAttachedTo("MobHuman", at);
            server.PlayerMan.SetAttachedEntity(pair.Player, mob);
            server.System<WGAugmentSystem>().Track(user, new WGAugmentSystem.PlayedCharacter(0, EntityUid.Invalid, mob, new(), new()));
            var uid = em.SpawnAttachedTo("WGProgenitorHeart", at);
            var heart = em.GetComponent<WGProgenitorHeartComponent>(uid);
            var hands = server.System<SharedHandsSystem>();
            void Touch() => em.EventBus.RaiseLocalEvent(uid, new InteractHandEvent(mob, uid));

            var jug = em.SpawnAttachedTo("Jug", at);
            Assert.That(hands.TryPickup(mob, jug));
            Touch();
            Assert.That(heart.Growing, Is.False);
            em.DeleteEntity(jug);
            Touch();
            for (var i = 0; i < 30; i++)
                server.System<WGProgenitorHeartSystem>().Pump((uid, heart));
            server.System<TagSystem>().AddTag(mob, "InstantDoAfters");
            Touch();
            var held = hands.GetActiveItem(mob);
            Assert.That(held, Is.Not.Null);
            var bladder = held!.Value;
            var chemistry = server.System<SharedSolutionContainerSystem>();
            Assert.That(chemistry.TryGetDrainableSolution(bladder, out _, out var liquid));
            Assert.That(liquid!.Volume, Is.EqualTo(FixedPoint2.New(25)));
            Assert.That(em.GetComponent<AmbientSoundComponent>(bladder).Enabled);
            var atm = em.SpawnAttachedTo("ComputerBankATM", at);
            em.GetComponent<ApcPowerReceiverComponent>(atm).Powered = true;
            em.EventBus.RaiseLocalEvent(bladder, new BeforeRangedInteractEvent(mob, bladder, atm, at, true));
            var stored = (HumanoidCharacterProfile) prefs.GetPreferences(user).Characters[0];
            Assert.That(stored.BankedIchor, Is.EqualTo(25));
            Assert.That(liquid.Volume, Is.EqualTo(FixedPoint2.Zero));
            Assert.That(em.GetComponent<AmbientSoundComponent>(bladder).Enabled, Is.False);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>The ATM rejects mixed ichor and leaves excess liquid when the bank fills.</summary>
    [Test]
    public async Task IchorDepositLimit()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var prefs = server.ResolveDependency<IServerPreferencesManager>();
        var user = pair.Player!.UserId;
        var map = await pair.CreateTestMap();
        var solutions = server.System<SharedSolutionContainerSystem>();
        var profile = HumanoidCharacterProfile.DefaultWithSpecies("Human").WithBioAugments("", 15, 990);
        Task save = default!;
        await server.WaitPost(() => save = prefs.SetProfile(user, 0, profile));
        await save;
        await server.WaitAssertion(() =>
        {
            var mob = em.SpawnAttachedTo("MobHuman", map.GridCoords);
            server.PlayerMan.SetAttachedEntity(pair.Player, mob);
            server.System<WGAugmentSystem>().Track(user, new WGAugmentSystem.PlayedCharacter(0, EntityUid.Invalid, mob, new(), new()));
            HumanoidCharacterProfile Stored() => (HumanoidCharacterProfile) prefs.GetPreferences(user).Characters[0];
            var vial = em.SpawnAttachedTo("BaseChemistryEmptyVial", map.GridCoords);
            Assert.That(solutions.TryGetDrainableSolution(vial, out var source, out var liquid));
            Assert.That(server.System<SharedHandsSystem>().TryPickupAnyHand(mob, vial));
            var atm = em.SpawnAttachedTo("ComputerBankATM", map.GridCoords);
            em.GetComponent<ApcPowerReceiverComponent>(atm).Powered = true;
            void Deposit() => em.EventBus.RaiseLocalEvent(vial,
                new BeforeRangedInteractEvent(mob, vial, atm, map.GridCoords, true));
            Assert.That(solutions.TryAddReagent(source!.Value, "WGProgenitorIchor", 12.5f));
            Assert.That(solutions.TryAddReagent(source.Value, "Water", 1));
            Deposit();
            Assert.That(Stored().BankedIchor, Is.EqualTo(990));
            Assert.That(liquid!.Volume, Is.EqualTo(FixedPoint2.New(13.5f)));
            solutions.RemoveReagent(source.Value, "Water", 1);
            Deposit();
            Deposit();
            Assert.That(Stored().BankedIchor, Is.EqualTo(1000));
            Assert.That(liquid.Volume, Is.EqualTo(FixedPoint2.New(2.5f)));
            Assert.That(Stored().BankedGoo, Is.EqualTo(15));
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Saved funds come from the server. A mixed order either settles in full or spends nothing.</summary>
    [Test]
    public async Task MixedOrder()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true });
        var server = pair.Server;
        var client = pair.Client;
        var prefs = server.ResolveDependency<IServerPreferencesManager>();
        var states = client.ResolveDependency<IStateManager>();
        await pair.RunTicksSync(1);
        await PoolManager.WaitUntil(client, () => states.CurrentState is LobbyState, 600);
        var user = client.ResolveDependency<IClientNetManager>().ServerChannel!.UserId;
        HumanoidCharacterProfile Stored() => (HumanoidCharacterProfile) prefs.GetPreferences(user).Characters[0];

        async Task Save(HumanoidCharacterProfile profile, bool authoritative = false)
        {
            Task write = default!;
            await server.WaitPost(() => write = prefs.SetProfile(user, 0, profile, authoritative));
            await PoolManager.WaitUntil(server, () => write.IsCompleted, 300);
            await write;
            await pair.RunTicksSync(3);
        }

        var initial = HumanoidCharacterProfile.DefaultWithSpecies("Human").WithBankBalance(100000)
            .WithBioAugments("", 60, 349);
        await Save(initial, true);
        var order = new Dictionary<string, int> { ["WGSecondaryHeart"] = 1, [Mantle] = 3, [Carapace] = 1 };
        await Save(Stored().WithBioOrder(order));
        Assert.That(Stored().BioAugments, Is.Empty);
        Assert.That(Stored().BankBalance, Is.EqualTo(100000));
        Assert.That(Stored().BankedIchor, Is.EqualTo(349));
        Assert.That(Stored().BankedGoo, Is.EqualTo(60));
        await Save(Stored().WithBioAugments("", ichor: 800).WithBioOrder(order));
        Assert.That(Stored().BankedIchor, Is.EqualTo(349), "The editor cannot invent ichor.");
        await Save(Stored().WithBioAugments("", ichor: 800), true);
        var pending = Stored().WithBioOrder(order);
        await Save(pending);
        Assert.That(Stored().BankedIchor, Is.EqualTo(450));
        Assert.That(Stored().BankedGoo, Is.EqualTo(30));
        Assert.That(Stored().BankBalance, Is.EqualTo(25000));
        await Save(pending);
        Assert.That(Stored().BankedIchor, Is.EqualTo(450));
        Assert.That(Stored().BankBalance, Is.EqualTo(25000));
        await Save(Stored().WithBioOrder(new() { [Carapace] = 3 }));
        Assert.That(Stored().BankedIchor, Is.EqualTo(50));
        Assert.That(Stored().BioAugments, Does.Contain(Carapace + "=3"));
        await Save(Stored().WithBioOrder(new() { [Carapace] = 0 }));
        Assert.That(Stored().BankedIchor, Is.EqualTo(50));

        var db = server.ResolveDependency<IServerDbManager>();
        var copy = new NetUserId(Guid.NewGuid());
        var saved = Stored();
        await db.InitPrefsAsync(copy, saved, default);
        var loaded = (HumanoidCharacterProfile) (await db.GetPlayerPreferencesAsync(copy, default))!.Characters[0];
        Assert.That(WGBankedChemical.SameBalances(saved, loaded));
        Assert.That(loaded.BioAugments, Is.EqualTo(saved.BioAugments));
        Assert.That(loaded.Augments, Is.Empty);
        await pair.CleanReturnAsync();
    }

    /// <summary>Only a valid floor strike spends serum and starts the action cooldown.</summary>
    [Test]
    public async Task RuptureCast()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var actions = server.System<SharedActionsSystem>();
        await server.WaitAssertion(() =>
        {
            NumobTestKit.Floor(pair, map, 14, 8, gravity: true);
            var caster = em.SpawnAttachedTo("MobHuman", NumobTestKit.Tile(map, 3, 3));
            em.SpawnAttachedTo("WallSolid", NumobTestKit.Tile(map, 3, 5));
            server.System<WGBioAugmentSystem>().Restore(caster, "Bio:1200:0:0:0:WGChimeraRupture=1");
            var host = em.GetComponent<WGBioHostComponent>(caster);
            var id = host.Actions["WGChimeraRupture"];
            var action = em.GetComponent<WorldTargetActionComponent>(id);
            var cast = (WGBioRuptureEvent) action.Event!;
            var now = server.ResolveDependency<IGameTiming>().CurTime;
            bool Cast(EntityCoordinates point)
            {
                cast.Target = point;
                actions.PerformAction(caster, null, id, action, cast, now, false);
                return cast.Handled;
            }

            var target = NumobTestKit.Tile(map, 9, 3);
            Assert.That(actions.ValidateWorldTarget(caster, target, (id, action)));
            Assert.That(Cast(NumobTestKit.Tile(map, 3, 5)), Is.False);
            Assert.That(Cast(NumobTestKit.Tile(map, 3, 6)), Is.False);
            Assert.That(Cast(NumobTestKit.Tile(map, 10, 3)), Is.False);
            Assert.That(Cast(NumobTestKit.Tile(map, -1, 3)), Is.False);
            Assert.That(host.Reserve.Fuel, Is.EqualTo(10 * WGBioReserve.Units));
            host.Reserve.DormantTicks = 1;
            Assert.That(Cast(target), Is.False);
            host.Reserve.DormantTicks = 0;
            host.Reserve.Fuel = 3 * WGBioReserve.Units;
            Assert.That(Cast(target), Is.False);
            Assert.That(host.Reserve.Fuel, Is.EqualTo(3 * WGBioReserve.Units));
            Assert.That(action.Cooldown, Is.Null);
            Assert.That(em.EntityQuery<WGBioRuptureComponent>().Any(), Is.False);

            host.Reserve.Fuel = 4 * WGBioReserve.Units;
            Assert.That(Cast(target));
            Assert.That(host.Reserve.Fuel, Is.Zero);
            Assert.That(action.Cooldown?.End, Is.EqualTo(now + TimeSpan.FromSeconds(25)));
            Assert.That(em.EntityQuery<WGBioRuptureComponent>().Single().Damage, Is.EqualTo(20));
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Blocking the marked tile during the warning prevents the strike.</summary>
    [Test]
    public async Task RuptureBlockedDuringWarning()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var center = NumobTestKit.Tile(map, 5, 5);
        EntityUid bystander = default;
        await server.WaitAssertion(() =>
        {
            NumobTestKit.Floor(pair, map, 10, 10, gravity: true);
            var caster = em.SpawnAttachedTo("MobHuman", NumobTestKit.Tile(map, 2, 5));
            bystander = em.SpawnAttachedTo("MobHuman", NumobTestKit.Tile(map, 6, 5));
            server.System<WGBioAugmentSystem>().Restore(caster, "Bio:480:0:0:0:WGChimeraRupture=3");
            var cast = new WGBioRuptureEvent { Performer = caster, Target = center };
            em.EventBus.RaiseLocalEvent(caster, cast);
            Assert.That(cast.Handled);
        });
        await pair.RunSeconds(0.5f);
        await server.WaitPost(() => em.SpawnAttachedTo("WallSolid", center));
        await pair.RunSeconds(1.2f);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.GetComponent<DamageableComponent>(bystander).Damage.DamageDict
                .GetValueOrDefault("Piercing").Int(), Is.Zero);
            Assert.That(em.EntityQuery<WGBioRuptureComponent>().Any(), Is.False);
            Assert.That(em.EntityQuery<MetaDataComponent>().Any(meta =>
                meta.EntityPrototype?.ID == "WGChimeraRuptureStrike"), Is.False);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>A marked tile hits once, after a dodge window, even if the caster walks into the blast.</summary>
    [TestCase(1, 20)]
    [TestCase(2, 30)]
    [TestCase(3, 40)]
    public async Task RuptureImpact(int stage, int damage)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var center = NumobTestKit.Tile(map, 6, 6);
        EntityUid caster = default, dodger = default, victim = default;
        int Piercing(EntityUid mob) => em.GetComponent<DamageableComponent>(mob)
            .Damage.DamageDict.GetValueOrDefault("Piercing").Int();

        await server.WaitAssertion(() =>
        {
            NumobTestKit.Floor(pair, map, 12, 12, gravity: true);
            caster = em.SpawnAttachedTo("MobHuman", NumobTestKit.Tile(map, 3, 6));
            dodger = em.SpawnAttachedTo("MobHuman", center);
            victim = em.SpawnAttachedTo("MobHuman", NumobTestKit.Tile(map, 9, 6));
            server.System<WGBioAugmentSystem>().Restore(caster, $"Bio:480:0:0:0:WGChimeraRupture={stage}");
            var cast = new WGBioRuptureEvent { Performer = caster, Target = center };
            em.EventBus.RaiseLocalEvent(caster, cast);
            Assert.That(cast.Handled);
        });
        await pair.RunSeconds(1f);
        await server.WaitAssertion(() =>
        {
            Assert.That(Piercing(dodger), Is.Zero);
            Assert.That(em.EntityQuery<WGBioRuptureComponent>().Count(), Is.EqualTo(1));
            var transform = server.System<SharedTransformSystem>();
            transform.SetCoordinates(dodger, NumobTestKit.Tile(map, 6, 9));
            transform.SetCoordinates(caster, NumobTestKit.Tile(map, 5, 6));
            transform.SetCoordinates(victim, center);
        });
        await pair.RunSeconds(0.7f);
        await server.WaitAssertion(() =>
        {
            Assert.That(Piercing(victim), Is.EqualTo(damage));
            Assert.That(Piercing(caster), Is.Zero);
            Assert.That(Piercing(dodger), Is.Zero);
            Assert.That(em.EntityQuery<WGBioRuptureComponent>().Any(), Is.False);
        });
        await pair.RunSeconds(1f);
        await server.WaitAssertion(() => Assert.That(Piercing(victim), Is.EqualTo(damage)));
        await pair.CleanReturnAsync();
    }

    /// <summary>Old DNA grants active mutations. Drop, dormancy and a second cast retract the blade.</summary>
    [TestCase(1)]
    [TestCase(2)]
    [TestCase(3)]
    public async Task ArmBlade(int stage)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var hands = server.System<SharedHandsSystem>();
        var map = await pair.CreateTestMap();
        EntityUid mob = default;
        await server.WaitAssertion(() =>
        {
            NumobTestKit.Floor(pair, map, 12, 12, gravity: true);
            mob = em.SpawnAttachedTo("MobHuman", NumobTestKit.Tile(map, 5, 5));
            var state = new WGBioReserve { Fuel = WGBioReserve.Capacity };
            state.Stages[Mantle] = state.Stages[Marrow] = state.Stages[Carapace] = stage;
            server.System<WGBioAugmentSystem>().Restore(mob, state.Pack());
            var host = em.GetComponent<WGBioHostComponent>(mob);
            Assert.That(host.Actions, Has.Count.EqualTo(3));
            var stamina = new BeforeStaminaDamageEvent(20);
            em.EventBus.RaiseLocalEvent(mob, ref stamina);
            Assert.That(stamina.Value, Is.EqualTo(20));
            foreach (var type in new[] { "Caustic", "Heat", "Piercing", "Slash" })
            {
                var damage = new DamageSpecifier(server.ProtoMan.Index<DamageTypePrototype>(type), 20);
                var ev = new DamageModifyEvent(damage);
                em.EventBus.RaiseLocalEvent(mob, ev);
                Assert.That(ev.Damage.DamageDict[type], Is.EqualTo(FixedPoint2.New(20)));
            }

            var cast = new WGChimeraArmBladeEvent { Performer = mob };
            host.Reserve.DormantTicks = 1;
            em.EventBus.RaiseLocalEvent(mob, cast);
            Assert.That(cast.Handled, Is.False);
            host.Reserve.DormantTicks = 0;
            var jug = em.SpawnAttachedTo("Jug", NumobTestKit.Tile(map, 5, 5));
            Assert.That(hands.TryPickup(mob, jug));
            em.EventBus.RaiseLocalEvent(mob, cast);
            Assert.That(cast.Handled, Is.False);
            em.DeleteEntity(jug);
            em.EventBus.RaiseLocalEvent(mob, cast);
            Assert.That(cast.Handled);
            Assert.That(host.Reserve.Fuel, Is.EqualTo(WGBioReserve.Capacity - WGBioReserve.Units));
            Assert.That(em.GetComponent<WGBioStatusComponent>(mob).Rate, Is.EqualTo(state.Rate(server.ProtoMan) + 240));
            var blade = hands.GetActiveItem(mob)!.Value;
            Assert.That(host.ArmBlade, Is.EqualTo(blade));
            Assert.That(hands.CanDrop(mob, blade), Is.False);
            var edge = em.GetComponent<MeleeWeaponComponent>(blade);
            var sword = em.SpawnAttachedTo("EnergySword", NumobTestKit.Tile(map, 6, 5));
            Assert.That(server.System<ItemToggleSystem>().TryActivate(sword));
            var plasma = em.GetComponent<MeleeWeaponComponent>(sword);
            Assert.That(edge.AttackRate, Is.EqualTo(plasma.AttackRate));
            Assert.That(edge.Damage.DamageDict["Slash"],
                Is.EqualTo(plasma.Damage.DamageDict["Slash"] + FixedPoint2.New(stage * 2)));

            var combat = server.System<WGMeleeCombatSystem>();
            var melee = server.System<SharedMeleeWeaponSystem>();
            var slash = melee.GetDamage(blade, mob, edge);
            var lit = melee.GetDamage(sword, mob, plasma);
            var bodyDamage = lit.GetTotal() - lit.DamageDict.GetValueOrDefault("Structural");
            Assert.That(slash.GetTotal(), Is.GreaterThan(bodyDamage).And.LessThan(bodyDamage * 1.15f));
            var reach = combat.SwingRange(mob, blade, edge.Range);
            Assert.That(combat.CurrentMode(mob, blade).ID, Is.EqualTo("WGMeleeModeSlash"));
            combat.CycleMode(mob);
            var skewer = combat.CurrentMode(mob, blade);
            Assert.That(skewer.ID, Is.EqualTo("WGChimeraSkewer"));
            Assert.That(skewer.ArmorPenetration, Is.EqualTo(0.25f));
            Assert.That(combat.SwingRange(mob, blade, edge.Range), Is.EqualTo(reach * 1.6f).Within(0.001f));
            Assert.That(combat.SwingAngle(mob, blade, edge.Angle).Degrees, Is.EqualTo(30).Within(0.001));
            var thrust = melee.GetDamage(blade, mob, edge);
            Assert.That(thrust.DamageDict["Piercing"], Is.EqualTo(thrust.GetTotal()));
            Assert.That(thrust.GetTotal(), Is.GreaterThan(FixedPoint2.Zero).And.LessThan(slash.GetTotal()));
            combat.CycleMode(mob);
            Assert.That(combat.CurrentMode(mob, blade).ID, Is.EqualTo("WGMeleeModeSunder"));
            if (stage == 1)
                Assert.That(server.System<WGAugmentDropRetractSystem>().TryRetract(mob, blade));
            if (stage == 2)
                server.System<WGBioAugmentSystem>().SetSleeping(mob, true);
        });
        await pair.RunSeconds(stage == 3 ? 15.5f : 1);
        await server.WaitAssertion(() =>
        {
            var host = em.GetComponent<WGBioHostComponent>(mob);
            if (stage == 3)
            {
                Assert.That(hands.GetActiveItem(mob), Is.Not.Null);
                Assert.That(host.Reserve.Fuel, Is.EqualTo(WGBioReserve.Capacity - 2 * WGBioReserve.Units));
                var retract = new WGChimeraArmBladeEvent { Performer = mob };
                em.EventBus.RaiseLocalEvent(mob, retract);
                Assert.That(retract.Handled);
            }

            Assert.That(host.ArmBlade, Is.Null);
            Assert.That(em.GetComponent<WGBioStatusComponent>(mob).Rate, Is.EqualTo(host.Reserve.Rate(server.ProtoMan)));
        });
        await pair.RunSeconds(1);
        await server.WaitAssertion(() => Assert.That(hands.GetActiveItem(mob), Is.Null));
        await pair.CleanReturnAsync();
    }

    /// <summary>Changing hands does not evade upkeep. Running dry frees the occupied hand.</summary>
    [Test]
    public async Task BladeStarvation()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var hands = server.System<SharedHandsSystem>();
        EntityUid mob = default, blade = default;
        await server.WaitAssertion(() =>
        {
            mob = em.SpawnAttachedTo("MobHuman", map.GridCoords);
            server.System<WGBioAugmentSystem>().Restore(mob, "Bio:132:0:0:0:WGChimeraMantle=1");
            em.EventBus.RaiseLocalEvent(mob, new WGChimeraArmBladeEvent { Performer = mob });
            blade = hands.GetActiveItem(mob)!.Value;
            var other = em.GetComponent<HandsComponent>(mob).Hands.Keys.Single(s => s != hands.GetActiveHand(mob)!.Name);
            Assert.That(hands.TrySetActiveHand(mob, other));
        });
        await pair.RunSeconds(1.25f);
        await server.WaitAssertion(() => Assert.That(hands.IsHolding(mob, blade)));
        await pair.RunSeconds(1);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.EntityExists(blade), Is.False);
            Assert.That(em.GetComponent<WGBioHostComponent>(mob).Reserve.Fuel, Is.Zero);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>The tendon transfers the marked weapon only if both hands and the path still allow it.</summary>
    [TestCase(1, "KitchenKnife", "hit")]
    [TestCase(2, "WeaponPistolMk58", "hit")]
    [TestCase(3, "WeaponPistolMk58", "hit")]
    [TestCase(1, "WeaponLaserCarbine", "hit")]
    [TestCase(1, "KitchenKnife", "distant")]
    [TestCase(1, "KitchenKnife", "swap")]
    [TestCase(1, "KitchenKnife", "cover")]
    [TestCase(1, "KitchenKnife", "occupied")]
    [TestCase(1, "WGChimeraArmBlade", "protected")]
    public async Task Snatch(int stage, string prototype, string outcome)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var hands = server.System<SharedHandsSystem>();
        var map = await pair.CreateTestMap();
        EntityUid caster = default, target = default, weapon = default;
        await server.WaitAssertion(() =>
        {
            NumobTestKit.Floor(pair, map, 15, 10, gravity: true);
            caster = em.SpawnAttachedTo("MobHuman", NumobTestKit.Tile(map, 3, 3));
            var at = NumobTestKit.Tile(map, 6 + stage + (outcome == "distant" ? 1 : 0), 3);
            target = em.SpawnAttachedTo("MobHuman", at);
            weapon = em.SpawnAttachedTo(prototype, at);
            Assert.That(hands.TryPickup(target, weapon));
            if (prototype == "WeaponLaserCarbine")
                Assert.That(server.System<SharedWieldableSystem>().TryWield(weapon, em.GetComponent<WieldableComponent>(weapon), target));

            server.System<WGBioAugmentSystem>().Restore(caster, $"Bio:1200:0:0:0:WGChimeraMarrow={stage}");
            var host = em.GetComponent<WGBioHostComponent>(caster);
            var id = host.Actions[Marrow];
            var action = em.GetComponent<EntityTargetActionComponent>(id);
            var cast = (WGChimeraSnatchEvent) action.Event!;
            cast.Target = target;
            server.System<SharedActionsSystem>().PerformAction(caster, null, id, action, cast,
                server.ResolveDependency<IGameTiming>().CurTime, false);
            var launched = outcome is not ("protected" or "distant");
            Assert.That(cast.Handled, Is.EqualTo(launched));
            Assert.That(action.Cooldown != null, Is.EqualTo(launched));
            Assert.That(host.Reserve.Fuel, Is.EqualTo((launched ? 7 : 10) * WGBioReserve.Units));
            Assert.That(hands.GetActiveItem(target), Is.EqualTo(weapon));
            Assert.That(em.EntityQuery<WGChimeraSnatchComponent>().Any(), Is.EqualTo(launched));

            switch (outcome)
            {
                case "swap":
                    var other = em.GetComponent<HandsComponent>(target).Hands.Keys.Single(s => s != hands.GetActiveHand(target)!.Name);
                    Assert.That(hands.TrySetActiveHand(target, other));
                    Assert.That(hands.TryPickup(target, em.SpawnAttachedTo("KitchenKnife", at)));
                    break;
                case "cover":
                    em.SpawnAttachedTo("WallSolid", NumobTestKit.Tile(map, 5, 3));
                    break;
                case "occupied":
                    Assert.That(hands.TryPickup(caster, em.SpawnAttachedTo("Jug", NumobTestKit.Tile(map, 3, 3))));
                    break;
            }
        });
        await pair.RunSeconds(1);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.EntityQuery<WGChimeraSnatchComponent>().Any(), Is.False);
            if (outcome == "hit")
            {
                Assert.That(hands.GetActiveItem(caster), Is.EqualTo(weapon));
                Assert.That(em.GetComponent<HandsComponent>(target).Hands.Values.All(h => h.HeldEntity == null));
                if (prototype == "WeaponLaserCarbine")
                    Assert.That(em.GetComponent<WieldableComponent>(weapon).Wielded, Is.False);
                return;
            }

            Assert.That(hands.IsHolding(target, weapon));
            if (outcome != "occupied")
                Assert.That(hands.GetActiveItem(caster), Is.Null);
            if (outcome == "swap")
                Assert.That(hands.GetActiveItem(target), Is.Not.Null);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Fire a real glob into a body, goggles or cover, then let its blindness clear.</summary>
    [TestCase("hit")]
    [TestCase("goggles")]
    [TestCase("cover")]
    public async Task Bile(string outcome)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid target = default;
        await server.WaitAssertion(() =>
        {
            NumobTestKit.Floor(pair, map, 14, 12, gravity: true);
            var user = em.SpawnAttachedTo("MobHuman", NumobTestKit.Tile(map, 3, 5));
            target = em.SpawnAttachedTo("MobHuman", NumobTestKit.Tile(map, 6, 5));
            if (outcome == "goggles")
                em.EnsureComponent<EyeProtectionComponent>(target);
            if (outcome == "cover")
                em.SpawnAttachedTo("WallSolid", NumobTestKit.Tile(map, 5, 5));
            server.System<WGBioAugmentSystem>().Restore(user, "Bio:1200:0:0:0:WGChimeraBile=3");
            var cast = new WGChimeraBileEvent { Performer = user, Target = NumobTestKit.Tile(map, 10, 5) };
            em.EventBus.RaiseLocalEvent(user, cast);
            Assert.That(cast.Handled, Is.False);
            cast.Target = NumobTestKit.Tile(map, 9, 5);
            em.EventBus.RaiseLocalEvent(user, cast);
            Assert.That(cast.Handled);
            Assert.That(em.GetComponent<WGBioHostComponent>(user).Reserve.Fuel, Is.EqualTo(7 * WGBioReserve.Units));
        });
        await pair.RunSeconds(0.65f);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.GetComponent<BlindableComponent>(target).IsBlind, Is.EqualTo(outcome == "hit"));
            Assert.That(em.EntityQuery<WGChimeraBileComponent>().Any(), Is.False);
        });
        await pair.RunSeconds(2);
        await server.WaitAssertion(() =>
        {
            var eyes = em.GetComponent<BlindableComponent>(target);
            Assert.That(eyes.IsBlind, Is.False);
            Assert.That(eyes.EyeDamage, Is.Zero);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Only exposed listeners stutter and lose peripheral vision, and both effects expire.</summary>
    [TestCase(1)]
    [TestCase(2)]
    [TestCase(3)]
    public async Task Shriek(int stage)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid listener = default;
        void Check(EntityUid mob, bool active)
        {
            Assert.That(em.HasComponent<StutteringAccentComponent>(mob), Is.EqualTo(active));
            Assert.That(server.System<StatusEffectsSystem>().HasStatusEffect(mob, RMCDazedSystem.StatusEffectDazed),
                Is.EqualTo(active));
        }

        await server.WaitAssertion(() =>
        {
            NumobTestKit.Floor(pair, map, 14, 14, gravity: true);
            EntityUid Body(int x, int y) => em.SpawnAttachedTo("MobHuman", NumobTestKit.Tile(map, x, y));
            var user = Body(5, 5);
            listener = Body(7, 5);
            var protectedMob = Body(4, 5);
            var muffs = em.SpawnAttachedTo("WGMeridianClothingEarsEarmuffs", NumobTestKit.Tile(map, 4, 5));
            Assert.That(server.System<InventorySystem>().TryEquip(protectedMob, muffs, "ears", silent: true, force: true));
            var distant = Body(5, 10);
            var hidden = Body(5, 2);
            em.SpawnAttachedTo("WallSolid", NumobTestKit.Tile(map, 5, 4));
            server.System<WGBioAugmentSystem>().Restore(user, $"Bio:1200:0:0:0:WGChimeraShriek={stage}");
            var cast = new WGChimeraShriekEvent { Performer = user };
            em.EventBus.RaiseLocalEvent(user, cast);
            Assert.That(cast.Handled);
            Assert.That(em.GetComponent<WGBioHostComponent>(user).Reserve.Fuel, Is.EqualTo(5 * WGBioReserve.Units));
            Check(user, false);
            Check(protectedMob, false);
            Check(distant, false);
            Check(hidden, false);
            Check(listener, true);
        });
        await pair.RunSeconds(stage + 0.6f);
        await server.WaitAssertion(() => Check(listener, true));
        await pair.RunSeconds(0.8f);
        await server.WaitAssertion(() => Check(listener, false));
        await pair.CleanReturnAsync();
    }

    /// <summary>Ribs leave occupied tiles open and collapse when broken or when their timer expires.</summary>
    [TestCase(1)]
    [TestCase(2)]
    [TestCase(3)]
    public async Task Rampart(int stage)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var ribs = new List<EntityUid>();
        await server.WaitAssertion(() =>
        {
            NumobTestKit.Floor(pair, map, 14, 10, gravity: true);
            var caster = em.SpawnAttachedTo("MobHuman", NumobTestKit.Tile(map, 3, 4));
            var occupied = NumobTestKit.Tile(map, 6, 3);
            em.SpawnAttachedTo("MobHuman", occupied);
            server.System<WGBioAugmentSystem>().Restore(caster, $"Bio:1200:0:0:0:WGChimeraCarapace={stage}");
            var host = em.GetComponent<WGBioHostComponent>(caster);
            var cast = new WGRibRampartEvent { Performer = caster, Target = occupied };
            em.EventBus.RaiseLocalEvent(caster, cast);
            Assert.That(cast.Handled, Is.False);
            cast.Target = NumobTestKit.Tile(map, 6, 4);
            em.EventBus.RaiseLocalEvent(caster, cast);
            Assert.That(cast.Handled);
            Assert.That(host.Reserve.Fuel, Is.EqualTo(4 * WGBioReserve.Units));
            var query = em.EntityQueryEnumerator<MetaDataComponent, TimedDespawnComponent>();
            while (query.MoveNext(out var uid, out var meta, out var timer))
            {
                if (meta.EntityPrototype?.ID != "WGChimeraRibs")
                    continue;

                Assert.That(timer.Lifetime, Is.EqualTo(2 + 2 * stage));
                Assert.That(em.GetComponent<TransformComponent>(uid).Coordinates, Is.Not.EqualTo(occupied));
                ribs.Add(uid);
            }

            Assert.That(ribs, Has.Count.EqualTo(2));
            var blunt = server.ProtoMan.Index<DamageTypePrototype>("Blunt");
            server.System<DamageableSystem>().TryChangeDamage(ribs[0], new DamageSpecifier(blunt, 60), true);
        });
        await pair.RunSeconds(0.5f);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.Deleted(ribs[0]));
            Assert.That(em.Deleted(ribs[1]), Is.False);
        });
        await pair.RunSeconds(2 + 2 * stage);
        await server.WaitAssertion(() => Assert.That(em.Deleted(ribs[1])));
        await pair.CleanReturnAsync();
    }
}
