#nullable enable
using System.Collections.Generic;
using Content.Client.Lobby;
using Content.Server.Database;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Preferences;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Robust.Client.GameObjects;
using Robust.Client.UserInterface;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Log;
using Robust.Shared.Maths;
using Robust.Shared.Network;
using Robust.Shared.Utility;
using ClientBodyRigSystem = Content.Client._WG.BodyRig.BodyRigSystem;

namespace Content.IntegrationTests.Tests._WG.BodyRig;

/// <summary>Underwear markings on a custom body: drawn over it and refitted only when the player has it so.</summary>
[TestOf(typeof(ClientBodyRigSystem))]
public sealed class BodyRigUnderwearTest
{
    private const string Underwear = "UndergarmentBottomBoxers";

    private static HumanoidCharacterProfile Profile()
    {
        var profile = HumanoidCharacterProfile.DefaultWithSpecies("Human");
        return profile.WithCharacterAppearance(profile.Appearance
            .WithMarkings(new List<Marking> { new(Underwear, new List<Color> { Color.Red }) }));
    }

    [Test]
    public async Task ShownOnlyWhenTicked()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        var entMan = client.EntMan;
        var bodies = client.System<ClientBodyRigSystem>();
        var sprites = client.System<SpriteSystem>();
        var lobby = client.ResolveDependency<IUserInterfaceManager>().GetUIController<LobbyUIController>();
        var profile = Profile();

        EntityUid doll = default;
        string key = default!;
        string layer = default!;
        await client.WaitPost(() =>
        {
            var sprite = (SpriteSpecifier.Rsi) client.ResolveDependency<MarkingManager>().Markings[Underwear].Sprites[0];
            layer = $"{Underwear}-{sprite.RsiState}";
            doll = lobby.LoadProfileEntity(profile, null, false);
            key = bodies.RegisterLocal(bodies.Template("Human", profile.Sex)!);
            entMan.GetComponent<HumanoidAppearanceComponent>(doll).BodyRig = key;
        });

        // Ticked, unticked and ticked again, as a player may in the creator.
        foreach (var shown in new[] { false, true, false, true })
        {
            await client.WaitPost(() =>
            {
                entMan.GetComponent<HumanoidAppearanceComponent>(doll).BodyRigUnderwear = shown;
                bodies.Refresh(doll);
            });
            await pair.RunTicksSync(5);
            await client.WaitAssertion(() =>
            {
                var sprite = new Entity<SpriteComponent?>(doll, entMan.GetComponent<SpriteComponent>(doll));
                Assert.That(sprites.LayerMapTryGet(sprite, ClientBodyRigSystem.BodyKey, out var body, false), Is.True, "The doll wears the body.");
                Assert.That(sprites.LayerMapTryGet(sprite, layer, out var index, false), Is.True, "The marking has a layer.");
                Assert.That(sprite.Comp![index].Visible, Is.EqualTo(shown));
                Assert.That(sprites.LayerMapTryGet(sprite, $"{layer}-displacement", out _, false), Is.EqualTo(shown),
                    "Underwear is refitted to the body while it shows there.");
                if (!shown)
                    return;

                Assert.That(index, Is.GreaterThan(body), "The body is drawn over the underwear.");
                Assert.That(sprites.LayerMapTryGet(sprite, "jumpsuit", out var jumpsuit, false), Is.True);
                Assert.That(index, Is.LessThan(jumpsuit), "The underwear is drawn over the jumpsuit.");
            });
        }

        await client.WaitPost(() =>
        {
            entMan.DeleteEntity(doll);
            bodies.ForgetLocal(key);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>A body made from a character that shows its underwear doesn't have the underwear as a part too.</summary>
    [Test]
    public async Task TickedUnderwearIsNoPart()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        var bodies = client.System<ClientBodyRigSystem>();
        var lobby = client.ResolveDependency<IUserInterfaceManager>().GetUIController<LobbyUIController>();

        await client.WaitAssertion(() =>
        {
            Assert.That(Parts(true), Is.EqualTo(Parts(false) - 1));

            int Parts(bool shown)
            {
                var profile = Profile().WithBodyRigUnderwear(shown);
                var doll = lobby.LoadProfileEntity(profile, null, false);
                var parts = bodies.Template("Human", profile.Sex, doll)!.Parts.Count;
                client.EntMan.DeleteEntity(doll);
                return parts;
            }
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task DatabaseRoundTrip()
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
        var ticked = Profile().WithBodyRigUnderwear(true);
        Assert.That(ticked.MemberwiseEquals(Profile()), Is.False, "The tick box is part of the profile.");
        await db.InitPrefsAsync(user, ticked);
        await db.SaveCharacterSlotAsync(user, Profile(), 1);

        var prefs = await db.GetPlayerPreferencesAsync(user);
        Assert.Multiple(() =>
        {
            Assert.That(((HumanoidCharacterProfile) prefs!.Characters[0]).BodyRigUnderwear, Is.True);
            Assert.That(((HumanoidCharacterProfile) prefs.Characters[1]).BodyRigUnderwear, Is.False);
        });

        await pair.CleanReturnAsync();
    }
}
