#nullable enable
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Content.IntegrationTests.Tests._WG.Numob;
using Content.Server._WG.BioAugments;
using Content.Shared._WG.BioAugments;
using Content.Shared.Actions;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction.Events;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.Preferences;
using Content.Shared.Throwing;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.Carcinoma;

/// <summary>Exercise the Avatar's temporary form on the original character.</summary>
[TestFixture]
public sealed class AvatarMoltTest
{
    private const string Molt = "WGChimeraMolt";

    /// <summary>Two full draws cover both top-tier mutations. Existing DNA only pays for new stages.</summary>
    [Test]
    public async Task IchorOnly()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        await server.WaitAssertion(() =>
        {
            var profile = HumanoidCharacterProfile.DefaultWithSpecies("Human")
                .WithBioAugments("", ichor: 1000)
                .WithBioOrder(new() { [Molt] = 3, ["WGChimeraCarapace"] = 3 });
            var both = WGBioOrder.Quote(profile, server.ProtoMan)!;
            Assert.That(both.IchorCost, Is.EqualTo(1000));
            Assert.That(both.GooCost, Is.Zero);
            Assert.That(both.CoversChemicals(profile));
            Assert.That(both.CoversChemicals(profile.WithBioAugments("", ichor: 999)), Is.False);
            Assert.That(WGBankedChemical.All, Is.EquivalentTo(new[] { WGBankedChemical.BlackGoo, WGBankedChemical.Ichor }));

            var upgrade = profile.WithBioAugments("Bio:1200:0:0:0:WGChimeraMolt=1")
                .WithBioOrder(new() { [Molt] = 3 });
            var quote = WGBioOrder.Quote(upgrade, server.ProtoMan)!;
            Assert.That(quote.IchorCost, Is.EqualTo(400));
            Assert.That(quote.Credits, Is.Zero);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Hunting keeps melee equipment, blocks guns and uses the stronger sprint boost.</summary>
    [TestCase(1, 1.25f)]
    [TestCase(2, 1.35f)]
    [TestCase(3, 1.45f)]
    public async Task Hunt(int stage, float speedFactor)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var bio = server.System<WGBioAugmentSystem>();
        var melee = server.System<SharedMeleeWeaponSystem>();
        var actions = server.System<SharedActionsSystem>();
        var time = server.ResolveDependency<IGameTiming>();
        await server.WaitAssertion(() =>
        {
            var mob = em.SpawnAttachedTo("MobHuman", map.GridCoords);
            var knife = em.SpawnAttachedTo("CombatKnife", map.GridCoords);
            var gun = em.SpawnAttachedTo("WeaponPistolMk58", map.GridCoords);
            Assert.That(server.System<SharedHandsSystem>().TryPickup(mob, knife, animate: false));
            var speed = em.GetComponent<MovementSpeedModifierComponent>(mob);
            var baseline = speed.CurrentSprintSpeed;
            var original = melee.GetDamage(knife, mob).GetTotal();
            int Slash() => melee.GetDamage(mob, mob).DamageDict.GetValueOrDefault("Slash").Int();
            var before = Slash();
            bool GunBlocked()
            {
                var attempt = new AttemptShootEvent(mob, null);
                em.EventBus.RaiseLocalEvent(gun, ref attempt);
                return attempt.Cancelled;
            }

            bio.Restore(mob, $"Bio:1200:0:0:0:WGChimeraMolt={stage},WGAdrenalGlands=3");
            var host = em.GetComponent<WGBioHostComponent>(mob);
            var id = host.Actions[Molt];
            var action = em.GetComponent<InstantActionComponent>(id);
            var cast = (WGChimeraMoltEvent) action.Event!;
            var now = time.CurTime;
            actions.PerformAction(mob, null, id, action, cast, now, false);
            Assert.That(cast.Handled, Is.False);
            Assert.That(host.Reserve.Fuel, Is.EqualTo(10 * WGBioReserve.Units));
            Assert.That(action.Cooldown, Is.Null);
            host.Reserve.Fuel = 20 * WGBioReserve.Units;
            actions.PerformAction(mob, null, id, action, cast, now, false);
            Assert.That(cast.Handled);
            Assert.That(host.MoltUntil, Is.EqualTo(now + TimeSpan.FromSeconds(12)));
            Assert.That(action.Cooldown?.End, Is.EqualTo(now + TimeSpan.FromSeconds(90)));
            Assert.That(melee.TryGetWeapon(mob, out var weapon, out _));
            Assert.That(weapon, Is.EqualTo(knife));
            Assert.That(Slash(), Is.EqualTo(before));
            Assert.That(melee.GetDamage(knife, mob).GetTotal(), Is.EqualTo(original));
            Assert.That(GunBlocked());
            Assert.That(speed.CurrentSprintSpeed, Is.EqualTo(baseline * speedFactor).Within(0.001f));
            Assert.That(host.Pounce, Is.Not.Null);
            var duplicate = new WGChimeraMoltEvent { Performer = mob };
            em.EventBus.RaiseLocalEvent(mob, duplicate);
            Assert.That(duplicate.Handled, Is.False);
            Assert.That(host.Reserve.Fuel, Is.EqualTo(10 * WGBioReserve.Units));

            em.EventBus.RaiseLocalEvent(mob, new WGBioSurgeEvent { Performer = mob });
            Assert.That(speed.CurrentSprintSpeed, Is.EqualTo(baseline * Math.Max(1.3f, speedFactor)).Within(0.001f));
            host.MoltUntil = host.SurgeUntil = TimeSpan.FromTicks(1);
            bio.Update(0f);
            Assert.That(em.HasComponent<WGChimeraMoltComponent>(mob), Is.False);
            Assert.That(host.Pounce, Is.Null);
            Assert.That(melee.TryGetWeapon(mob, out weapon, out _));
            Assert.That(weapon, Is.EqualTo(knife));
            Assert.That(Slash(), Is.EqualTo(before));
            Assert.That(GunBlocked(), Is.False);
            Assert.That(speed.CurrentSprintSpeed, Is.EqualTo(baseline).Within(0.001f));
            Assert.That(action.Cooldown?.End, Is.EqualTo(now + TimeSpan.FromSeconds(90)));
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Only a live hunt can pounce, and a wall blocks the path.</summary>
    [Test]
    public async Task Pounce()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid hunter = default, blade = default;
        await server.WaitAssertion(() =>
        {
            NumobTestKit.Floor(pair, map, 14, 12, gravity: true);
            hunter = em.SpawnAttachedTo("MobHuman", NumobTestKit.Tile(map, 3, 4));
            em.SpawnAttachedTo("WallSolid", NumobTestKit.Tile(map, 3, 5));
            server.System<WGBioAugmentSystem>().Restore(hunter, "Bio:3600:0:0:0:WGChimeraMolt=2,WGChimeraMantle=1");
            var host = em.GetComponent<WGBioHostComponent>(hunter);
            em.EventBus.RaiseLocalEvent(hunter, new WGChimeraArmBladeEvent { Performer = hunter });
            blade = host.ArmBlade!.Value;
            var jump = new WGChimeraPounceEvent { Performer = hunter, Target = NumobTestKit.Tile(map, 8, 4) };
            em.EventBus.RaiseLocalEvent(hunter, jump);
            Assert.That(jump.Handled, Is.False);
            em.EventBus.RaiseLocalEvent(hunter, new WGChimeraMoltEvent { Performer = hunter });
            var id = host.Pounce!.Value;
            var action = em.GetComponent<WorldTargetActionComponent>(id);
            var cast = (WGChimeraPounceEvent) action.Event!;
            bool Jump(int x, int y)
            {
                cast.Target = NumobTestKit.Tile(map, x, y);
                server.System<SharedActionsSystem>().PerformAction(hunter, null, id, action, cast,
                    server.ResolveDependency<IGameTiming>().CurTime, false);
                return cast.Handled;
            }

            Assert.That(Jump(3, 7), Is.False);
            Assert.That(Jump(9, 4), Is.False);
            Assert.That(Jump(8, 4));
            Assert.That(action.Cooldown, Is.Not.Null);
            Assert.That(em.HasComponent<ThrownItemComponent>(hunter));
        });
        await pair.RunSeconds(1);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.GetComponent<TransformComponent>(hunter).Coordinates.Position.X,
                Is.GreaterThan(NumobTestKit.Tile(map, 5, 4).Position.X));
            Assert.That(server.System<SharedHandsSystem>().GetActiveItem(hunter), Is.EqualTo(blade));
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Damage, suppression, cryosleep, unconsciousness and removing the gene all stop a molt.</summary>
    [Test]
    public async Task Interruptions()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var bio = server.System<WGBioAugmentSystem>();
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            void Interrupt(Action<EntityUid> stop)
            {
                var mob = em.SpawnAttachedTo("MobHuman", map.GridCoords);
                bio.Restore(mob, "Bio:1320:0:0:0:WGChimeraMolt=2");
                var host = em.GetComponent<WGBioHostComponent>(mob);
                em.EventBus.RaiseLocalEvent(mob, new WGChimeraMoltEvent { Performer = mob });
                Assert.That(em.HasComponent<WGChimeraMoltComponent>(mob));
                stop(mob);
                Assert.That(host.MoltUntil, Is.EqualTo(TimeSpan.Zero));
                Assert.That(host.Pounce, Is.Null);
                Assert.That(em.HasComponent<WGChimeraMoltComponent>(mob), Is.False);
            }

            Interrupt(mob =>
            {
                var bleed = new WGBloodLostEvent(10);
                em.EventBus.RaiseLocalEvent(mob, ref bleed);
            });
            Interrupt(mob =>
            {
                var pen = em.SpawnAttachedTo("WGBioSuppressant", map.GridCoords);
                em.EventBus.RaiseLocalEvent(pen, new UseInHandEvent(mob));
            });
            Interrupt(mob => bio.SetSleeping(mob, true));
            Interrupt(mob => server.System<MobStateSystem>().ChangeMobState(mob, MobState.Critical));
            Interrupt(mob => Assert.That(bio.AdminEdit(mob,
                new WGBioEdit(WGBioCommand.Remove, Molt, 0), false), Is.Null));
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>A bystander sees the outer body appear and fade without receiving private DNA.</summary>
    [Test]
    public async Task ObservedMolt()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var map = await pair.CreateTestMap();
        var previous = pair.Player!.AttachedEntity;
        EntityUid caster = default;
        await server.WaitPost(() =>
        {
            NumobTestKit.Floor(pair, map, 10, 10, gravity: true);
            var viewer = server.EntMan.SpawnAttachedTo("MobHuman", NumobTestKit.Tile(map, 4, 4));
            server.PlayerMan.SetAttachedEntity(pair.Player, viewer);
            caster = server.EntMan.SpawnAttachedTo("MobHuman", NumobTestKit.Tile(map, 5, 4));
            server.System<WGBioAugmentSystem>().Restore(caster, "Bio:2400:0:0:0:WGChimeraMolt=3");
        });
        await pair.RunSeconds(1);
        var body = pair.ToClientUid(caster);
        var sprites = client.System<SpriteSystem>();
        void Check(bool active)
        {
            Assert.That(client.EntMan.HasComponent<WGBioStatusComponent>(body), Is.False);
            Assert.That(client.EntMan.HasComponent<WGChimeraMoltComponent>(body), Is.EqualTo(active));
            Assert.That(client.EntMan.HasComponent<WGChimeraAppearanceComponent>(body), Is.EqualTo(!active));
            var sprite = client.EntMan.GetComponent<SpriteComponent>(body);
            Assert.That(sprites.LayerMapTryGet((body, sprite), "wg-chimera-left", out _, false), Is.EqualTo(!active));
            Assert.That(sprites.LayerMapTryGet((body, sprite), "wg-avatar-molt", out var index, false), Is.EqualTo(active));
            if (active)
                Assert.That(sprite[index].Visible);
        }

        await client.WaitAssertion(() => Check(false));
        await server.WaitPost(() => server.EntMan.EventBus.RaiseLocalEvent(caster,
            new WGChimeraMoltEvent { Performer = caster }));
        await pair.RunSeconds(1);
        await client.WaitAssertion(() => Check(true));
        await pair.RunSeconds(11.5f);
        await client.WaitAssertion(() => Check(false));
        await server.WaitPost(() => server.PlayerMan.SetAttachedEntity(pair.Player, previous));
        await pair.CleanReturnAsync();
    }
}
