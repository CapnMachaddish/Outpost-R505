using System.Collections.Generic;
using System.Linq;
using Content.Server.Database;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.CharacterSize;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Preferences;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Log;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Network;
using Robust.Shared.Physics.Components;

namespace Content.IntegrationTests.Tests._WG.CharacterSize;

/// <summary>A profile's density is limited by the server, saved beside its markings and weighed on the body.</summary>
[TestFixture]
[TestOf(typeof(WGBodyDensity))]
public sealed class BodyDensityTest
{
    private const string Tattoo = "TattooHiveChest";

    private static HumanoidCharacterProfile Profile()
    {
        var profile = HumanoidCharacterProfile.DefaultWithSpecies("Human");
        return profile.WithCharacterAppearance(profile.Appearance
            .WithMarkings(new List<Marking> { new(Tattoo, new List<Color> { Color.Red }) }));
    }

    [Test]
    public async Task ServerLimitsAndWeighsIt()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var collection = server.ResolveDependency<IDependencyCollection>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var crafted = Profile().WithDensity(40f);
            Assert.That(crafted.MemberwiseEquals(Profile()), Is.False, "Density is part of the profile.");
            crafted.EnsureValid(server.PlayerMan.Sessions.First(), collection);
            Assert.That(crafted.Density, Is.EqualTo(WGBodyDensity.Maximum));
            Assert.That(crafted.Clone().Density, Is.EqualTo(WGBodyDensity.Maximum));

            var humanoids = server.EntMan.System<SharedHumanoidAppearanceSystem>();
            var mob = server.EntMan.SpawnAtPosition("MobHuman", map.GridCoords);
            humanoids.LoadProfile(mob, Profile());
            var physics = server.EntMan.GetComponent<PhysicsComponent>(mob);
            var mass = physics.FixturesMass;
            humanoids.LoadProfile(mob, crafted);
            Assert.That(physics.FixturesMass, Is.EqualTo(mass * WGBodyDensity.Maximum).Within(0.01f));

            var copy = server.EntMan.SpawnAtPosition("MobHuman", map.GridCoords);
            humanoids.CloneAppearance(mob, copy);
            Assert.That(server.EntMan.System<BodyRigShapeSystem>().Metrics(copy).Density, Is.EqualTo(WGBodyDensity.Maximum));

            humanoids.LoadProfile(mob, Profile());
            Assert.That(physics.FixturesMass, Is.EqualTo(mass).Within(0.01f));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task DatabaseKeepsIt()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var cfg = server.ResolveDependency<IConfigurationManager>();
        var opsLog = server.ResolveDependency<ILogManager>().GetSawmill("db.ops");
        var builder = new DbContextOptionsBuilder<SqliteServerDbContext>();
        var conn = new SqliteConnection("Data Source=:memory:");
        conn.Open();
        builder.UseSqlite(conn);
        var db = new ServerDbSqlite(() => builder.Options, true, cfg, true, opsLog);

        var user = new NetUserId(Guid.NewGuid());
        await db.InitPrefsAsync(user, Profile().WithDensity(0.85f));
        await db.SaveCharacterSlotAsync(user, Profile(), 1);

        var prefs = await db.GetPlayerPreferencesAsync(user);
        var light = (HumanoidCharacterProfile) prefs!.Characters[0];
        var plain = (HumanoidCharacterProfile) prefs.Characters[1];
        Assert.Multiple(() =>
        {
            Assert.That(light.Density, Is.EqualTo(0.85f).Within(0.0001f));
            Assert.That(light.Appearance.Markings.Select(m => m.MarkingId), Is.EqualTo(new[] { Tattoo }), "The entry is no marking.");
            Assert.That(plain.Density, Is.EqualTo(1f));
        });

        await pair.CleanReturnAsync();
    }
}
