#nullable enable
using System.Linq;
using Content.Server._WG.Cyborgs;
using Content.Server.Database;
using Content.Shared._Common.Consent;
using Content.Shared._WG.Genitals.Profile;
using Content.Shared.DetailExaminable;
using Content.Shared.GameTicking;
using Content.Shared.Preferences;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Log;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.UnitTesting;

namespace Content.IntegrationTests.Tests._WG.Cyborgs;

/// <summary>The cyborg description through validation and the DB, and onto a spawned chassis.</summary>
[TestFixture]
[TestOf(typeof(WGBorgDescriptionSystem))]
public sealed class BorgDescriptionTest
{
    private const string Text = "A dented chassis with a painted wolf on its plating.";

    [Test]
    public async Task ProfileRoundTripTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var db = GetDb(server);
        var user = new NetUserId(Guid.NewGuid());

        HumanoidCharacterProfile valid = default!;
        HumanoidCharacterProfile tagged = default!;
        HumanoidCharacterProfile longer = default!;
        await server.WaitAssertion(() =>
        {
            var profile = HumanoidCharacterProfile.DefaultWithSpecies();
            valid = (HumanoidCharacterProfile) profile.WithCyborgDescription(Text).Validated(pair.Player!, IoCManager.Instance!);
            tagged = (HumanoidCharacterProfile) profile.WithCyborgDescription($"[color=red]{Text}[/color]").Validated(pair.Player!, IoCManager.Instance!);
            longer = (HumanoidCharacterProfile) profile.WithCyborgDescription(new string('a', HumanoidCharacterProfile.MaxDescLength + 10)).Validated(pair.Player!, IoCManager.Instance!);
        });

        Assert.Multiple(() =>
        {
            Assert.That(valid.CyborgDescription, Is.EqualTo(Text));
            Assert.That(tagged.CyborgDescription, Is.EqualTo(Text), "validation strips formatting tags");
            Assert.That(longer.CyborgDescription, Has.Length.EqualTo(HumanoidCharacterProfile.MaxDescLength));
            Assert.That(valid.Clone().CyborgDescription, Is.EqualTo(Text), "copies keep the description");
            Assert.That(valid.MemberwiseEquals(valid.WithCyborgDescription(string.Empty)), Is.False);
        });

        await db.InitPrefsAsync(user, valid);
        var prefs = await db.GetPlayerPreferencesAsync(user);
        var loaded = (HumanoidCharacterProfile) prefs!.Characters.Single().Value;
        Assert.That(loaded.CyborgDescription, Is.EqualTo(Text));

        await pair.CleanReturnAsync();
    }

    /// <summary>A spawned chassis shows the description; a humanoid, or an empty description, adds nothing.</summary>
    [Test]
    public async Task SpawnTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var session = pair.Player!;

        await server.WaitAssertion(() =>
        {
            var station = entMan.Spawn(null, MapCoordinates.Nullspace);
            var profile = HumanoidCharacterProfile.DefaultWithSpecies().WithCyborgDescription(Text);

            var borg = entMan.SpawnAttachedTo("BorgChassisGeneric", map.GridCoords);
            entMan.EventBus.RaiseLocalEvent(borg, new PlayerSpawnCompleteEvent(borg, session, null, false, true, 1, station, profile), true);
            Assert.That(entMan.TryGetComponent<DetailExaminableComponent>(borg, out var detail), Is.True, "the chassis has no description");
            Assert.That(detail!.Content, Is.EqualTo(Text));

            var blank = entMan.SpawnAttachedTo("BorgChassisGeneric", map.GridCoords);
            var empty = profile.WithCyborgDescription(string.Empty);
            entMan.EventBus.RaiseLocalEvent(blank, new PlayerSpawnCompleteEvent(blank, session, null, false, true, 2, station, empty), true);
            Assert.That(entMan.HasComponent<DetailExaminableComponent>(blank), Is.False, "an empty description was added");

            var human = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var before = entMan.TryGetComponent<DetailExaminableComponent>(human, out var own) ? own.Content : null;
            entMan.EventBus.RaiseLocalEvent(human, new PlayerSpawnCompleteEvent(human, session, null, false, true, 3, station, profile), true);
            Assert.That(entMan.TryGetComponent<DetailExaminableComponent>(human, out var after) ? after.Content : null,
                Is.EqualTo(before), "a humanoid took the cyborg description");

            entMan.DeleteEntity(borg);
            entMan.DeleteEntity(blank);
            entMan.DeleteEntity(human);
            entMan.DeleteEntity(station);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The adult cyborg description lands on the chassis and needs adult content on for both and the player present.</summary>
    [Test]
    public async Task AdultDescriptionTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var session = pair.Player!;

        await server.WaitAssertion(() =>
        {
            var adult = entMan.System<WGBorgAdultDescriptionSystem>();
            var station = entMan.Spawn(null, MapCoordinates.Nullspace);
            var profile = HumanoidCharacterProfile.DefaultWithSpecies();
            profile = profile.WithGenitals(profile.Genitals.WithBorgNsfwText(Text));

            var borg = entMan.SpawnAttachedTo("BorgChassisGeneric", map.GridCoords);
            entMan.EventBus.RaiseLocalEvent(borg, new PlayerSpawnCompleteEvent(borg, session, null, false, true, 1, station, profile), true);
            Assert.That(entMan.TryGetComponent<WGBorgAdultDescriptionComponent>(borg, out var comp), Is.True, "the chassis has no adult description");
            Assert.That(comp!.Text, Is.EqualTo(Text));
            Assert.That(comp.Author, Is.EqualTo(session.UserId));
            Assert.That(adult.IsAuthorAboard((borg, comp)), Is.False, "nobody plays the cyborg");
            var played = session.AttachedEntity;
            server.PlayerMan.SetAttachedEntity(session, borg);
            Assert.That(adult.IsAuthorAboard((borg, comp)), Is.True);
            server.PlayerMan.SetAttachedEntity(session, played);

            var human = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            entMan.EventBus.RaiseLocalEvent(human, new PlayerSpawnCompleteEvent(human, session, null, false, true, 2, station, profile), true);
            Assert.That(entMan.HasComponent<WGBorgAdultDescriptionComponent>(human), Is.False, "a humanoid took the cyborg text");

            Assert.That(adult.MayRead(human, borg), Is.False, "nobody has adult content on");
            var master = GenitalProfileValidator.GetSettings(server.ProtoMan).MasterConsent;
            entMan.EnsureComponent<ConsentComponent>(human).ConsentSettings.Toggles[master] = "on";
            Assert.That(adult.MayRead(human, borg), Is.False, "the cyborg's player has it off");
            entMan.EnsureComponent<ConsentComponent>(borg).ConsentSettings.Toggles[master] = "on";
            Assert.That(adult.MayRead(human, borg), Is.False, "nobody is playing the cyborg");
            Assert.That(adult.MayRead(borg, borg), Is.True, "their own is theirs to read");

            entMan.DeleteEntity(borg);
            entMan.DeleteEntity(human);
            entMan.DeleteEntity(station);
        });

        await pair.CleanReturnAsync();
    }

    private static ServerDbSqlite GetDb(RobustIntegrationTest.ServerIntegrationInstance server)
    {
        var cfg = server.ResolveDependency<IConfigurationManager>();
        var opsLog = server.ResolveDependency<ILogManager>().GetSawmill("db.ops");
        var builder = new DbContextOptionsBuilder<SqliteServerDbContext>();
        var conn = new SqliteConnection("Data Source=:memory:");
        conn.Open();
        builder.UseSqlite(conn);
        return new ServerDbSqlite(() => builder.Options, true, cfg, true, opsLog);
    }
}
