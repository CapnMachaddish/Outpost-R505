#nullable enable
using System.Linq;
using Content.Client._WG.Carcinoma;
using Content.Client.Audio;
using Content.IntegrationTests.Tests._WG.Numob;
using Content.Shared._Mono.CCVar;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.DoAfter;
using Content.Shared.Kitchen;
using Content.Shared.Mobs.Systems;
using Content.Shared.Nutrition.Components;
using Robust.Shared.Audio.Components;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Carcinoma;

/// <summary>Exercise the Avatar's local presentation and single knife harvest.</summary>
[TestFixture]
public sealed class AvatarFightTest
{
    /// <summary>The bar follows replicated damage. The track respects settings, range, and death.</summary>
    [Test]
    public async Task NearbyAvatar()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var fight = client.System<WGAvatarFightSystem>();
        var music = client.System<ContentAudioSystem>();
        var previous = pair.Player!.AttachedEntity;
        EntityUid crew = default, boss = default, stream = default;
        await server.WaitAssertion(() =>
        {
            NumobTestKit.Floor(pair, map, 24, 12, gravity: true);
            crew = em.SpawnAttachedTo("MobHuman", NumobTestKit.Tile(map, 6, 6));
            boss = NumobTestKit.Mob(em, "WGHeartAvatar", NumobTestKit.Tile(map, 3, 6));
            server.PlayerMan.SetAttachedEntity(pair.Player, crew);
        });
        await pair.RunSeconds(1);
        await client.WaitAssertion(() =>
        {
            Assert.That(fight.Health, Is.EqualTo(1f).Within(0.01f));
            Assert.That(fight.Stream, Is.Not.Null);
            stream = fight.Stream!.Value;
            var audio = client.EntMan.GetComponent<AudioComponent>(stream);
            Assert.That(audio.FileName, Does.EndWith("vitamass.ogg"));
            Assert.That(audio.Params.Loop);
            client.CfgMan.SetCVar(MonoCVars.CombatMusicEnabled, false);
        });
        await server.WaitPost(() =>
        {
            var blunt = server.ProtoMan.Index<DamageTypePrototype>("Blunt");
            server.System<DamageableSystem>().TryChangeDamage(boss, new DamageSpecifier(blunt, 1400), true);
        });
        await pair.RunSeconds(0.5f);
        await client.WaitAssertion(() =>
        {
            Assert.That(fight.Health, Is.EqualTo(0.6f).Within(0.01f));
            Assert.That(fight.HealthPercent, Is.EqualTo(60));
            Assert.That(fight.Stream, Is.Null);
            Assert.That(client.EntMan.EntityExists(stream), Is.False);
            client.CfgMan.SetCVar(MonoCVars.CombatMusicEnabled, true);
            music.PauseMusicWolfgate(WgMusicPauseReason.SoundtrackMute);
        });
        await pair.RunSeconds(0.25f);
        await client.WaitAssertion(() =>
        {
            Assert.That(fight.Stream, Is.Null);
            music.ResumeMusicWolfgate(WgMusicPauseReason.SoundtrackMute);
        });
        await pair.RunSeconds(0.25f);
        await client.WaitAssertion(() => Assert.That(fight.Stream, Is.Not.Null));
        await server.WaitPost(() => server.System<SharedTransformSystem>()
            .SetCoordinates(crew, NumobTestKit.Tile(map, 19, 6)));
        await pair.RunSeconds(0.5f);
        await client.WaitAssertion(() =>
        {
            Assert.That(fight.Health, Is.Null);
            Assert.That(fight.Stream, Is.Null);
        });
        await server.WaitPost(() => server.System<SharedTransformSystem>()
            .SetCoordinates(crew, NumobTestKit.Tile(map, 6, 6)));
        await pair.RunSeconds(0.5f);
        await client.WaitAssertion(() =>
        {
            Assert.That(fight.Stream, Is.Not.Null);
            stream = fight.Stream!.Value;
        });
        await server.WaitAssertion(() =>
        {
            var blunt = server.ProtoMan.Index<DamageTypePrototype>("Blunt");
            server.System<DamageableSystem>().TryChangeDamage(boss, new DamageSpecifier(blunt, 2100), true);
            Assert.That(server.System<MobStateSystem>().IsDead(boss));
        });
        await pair.RunSeconds(0.5f);
        await client.WaitAssertion(() =>
        {
            Assert.That(fight.Health, Is.Null);
            Assert.That(fight.Stream, Is.Null);
            Assert.That(client.EntMan.EntityExists(stream), Is.False);
        });
        await server.WaitPost(() => server.PlayerMan.SetAttachedEntity(pair.Player, previous));
        await pair.CleanReturnAsync();
    }

    /// <summary>Two knives finishing together remove one corpse and yield exactly one crest.</summary>
    [Test]
    public async Task HarvestOnce()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid boss = default;
        int Count(string id) => em.EntityQuery<MetaDataComponent>().Count(meta => meta.EntityPrototype?.ID == id);

        await server.WaitAssertion(() =>
        {
            NumobTestKit.Floor(pair, map, 8, 8, gravity: true);
            boss = NumobTestKit.Mob(em, "WGHeartAvatar", NumobTestKit.Tile(map, 4, 4));
            var blunt = server.ProtoMan.Index<DamageTypePrototype>("Blunt");
            server.System<DamageableSystem>().TryChangeDamage(boss, new DamageSpecifier(blunt, 3500), true);
            Assert.That(server.System<MobStateSystem>().IsDead(boss));
        });
        await pair.RunSeconds(0.5f);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.GetComponent<ButcherableComponent>(boss).SpawnedEntities, Has.Count.EqualTo(1));
            Assert.That(Count("WGAvatarCrest"), Is.Zero);
            Assert.That(em.GetComponent<ButcherableComponent>(boss).Type, Is.EqualTo(ButcheringType.Knife));
            var actions = server.System<SharedDoAfterSystem>();
            for (var i = 0; i < 2; i++)
            {
                var coords = NumobTestKit.Tile(map, 3 + i * 2, 4);
                var user = em.SpawnAttachedTo("MobHuman", coords);
                var knife = em.SpawnAttachedTo("KitchenKnife", coords);
                Assert.That(actions.TryStartDoAfter(new DoAfterArgs(em, user, 0.5f,
                    new SharpDoAfterEvent(), knife, target: boss, used: knife)));
            }
        });
        await pair.RunSeconds(1);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.EntityExists(boss), Is.False);
            Assert.That(Count("WGAvatarCrest"), Is.EqualTo(1));
        });
        await pair.CleanReturnAsync();
    }
}
