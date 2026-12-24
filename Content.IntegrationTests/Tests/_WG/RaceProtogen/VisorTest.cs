#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.RaceProtogen.Visor;
using Content.Server.Chat.Systems;
using Content.Server.Humanoid;
using Content.Shared._WG.RaceProtogen.Visor;
using Content.Shared.Bed.Sleep;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Inventory;
using Content.Shared.Stealth.Components;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.RaceProtogen;

/// <summary>A visor holds a mood, reacts to its owner, says nothing while covered, and leaves the marking alone.</summary>
[TestFixture]
[TestOf(typeof(WGProtogenVisorSystem))]
public sealed class VisorTest : WolfmedGameTest
{
    private const string Calm = "WGVisorCalm";
    private const string Blank = "WGVisorBlank";

    public override PoolSettings PoolSettings => PsDisconnected;

    [Test]
    public async Task HoldsAMoodAndReacts()
    {
        var map = await CreateTestMap();
        Entity<WGProtogenVisorComponent> visor = default;

        await Server.WaitAssertion(() =>
        {
            visor = SpawnProtogen(map);
            var visors = SEntMan.System<WGProtogenVisorSystem>();
            Assert.That(visors.TryHold(visor, "WGVisorDark"), Is.False, "a visor can play dead.");
            Assert.That(visors.TryHold(visor, Calm), Is.True);
            Assert.That(visor.Comp!.Shown?.Id, Is.EqualTo(Calm));
            Assert.That(visors.TryHold(visor, Blank), Is.False, "two moods in a row.");
        });

        await RunSeconds(1);
        await Server.WaitAssertion(() => SEntMan.System<ChatSystem>().TryEmoteWithoutChat(visor, "Laugh"));
        await RunSeconds(1);
        await Server.WaitAssertion(() => Assert.That(visor.Comp!.Shown?.Id, Is.EqualTo("WGVisorLaugh"), "a laugh didn't show."));

        await RunSeconds(2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.System<WGProtogenVisorSystem>().TryHold(visor, Calm), Is.True, "the held mood can't end a laugh.");
            Assert.That(visor.Comp!.Shown?.Id, Is.EqualTo(Calm));
            SEntMan.System<ChatSystem>().TryEmoteWithoutChat(visor, "Laugh");
        });

        await RunSeconds(6);
        await Server.WaitAssertion(() =>
        {
            Assert.That(visor.Comp!.Shown?.Id, Is.EqualTo(Calm), "the held mood didn't come back.");
            Assert.That(SEntMan.System<WGProtogenVisorSystem>().TryHold(visor, Blank), Is.True);
            SEntMan.System<ChatSystem>().TryEmoteWithoutChat(visor, "Laugh");
        });

        await RunSeconds(1);
        await Server.WaitAssertion(() =>
        {
            Assert.That(visor.Comp!.Shown?.Id, Is.EqualTo(Blank), "a blank visor gave a laugh away.");
            Assert.That(SEntMan.GetComponent<HumanoidAppearanceComponent>(visor).MarkingSet.Markings[MarkingCategories.Snout].Single().MarkingColors[0],
                Is.EqualTo(Color.Red), "the character's own colour changed.");
        });
    }

    [Test]
    public async Task CoveredOrAsleepItGivesNothingAway()
    {
        var map = await CreateTestMap();
        Entity<WGProtogenVisorComponent> visor = default;

        await Server.WaitAssertion(() =>
        {
            visor = SpawnProtogen(map);
            Assert.That(SEntMan.System<WGProtogenVisorSystem>().TryHold(visor, Calm), Is.True);
            var mask = SEntMan.SpawnAttachedTo("ClothingMaskGas", map.GridCoords);
            Assert.That(SEntMan.System<InventorySystem>().TryEquip(visor, mask, "mask", silent: true, force: true), Is.True);
        });

        await RunSeconds(1.5f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(visor.Comp!.Shown, Is.Null, "a mood was sent through a gas mask.");
            Assert.That(SEntMan.System<InventorySystem>().TryUnequip(visor, "mask", silent: true, force: true), Is.True);
        });

        await RunSeconds(1.5f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(visor.Comp!.Shown?.Id, Is.EqualTo(Calm));
            SEntMan.EnsureComponent<StealthComponent>(visor);
        });

        await RunSeconds(1.5f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(visor.Comp!.Shown, Is.Null, "a mood was sent through a cloak.");
            SEntMan.RemoveComponent<StealthComponent>(visor);
            Assert.That(SEntMan.System<SleepingSystem>().TrySleeping(visor.Owner), Is.True);
        });

        await RunSeconds(1.5f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(visor.Comp!.Shown?.Id, Is.EqualTo("WGVisorSleep"));
            Assert.That(SEntMan.System<WGProtogenVisorSystem>().TryHold(visor, null), Is.False, "changed its mood asleep.");
        });
    }

    /// <summary>Every visor in the list is one a Protogen can wear, with a screen to colour.</summary>
    [Test]
    public async Task EveryVisorHasItsScreen()
    {
        var map = await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var visor = SpawnProtogen(map);
            Assert.That(visor.Comp!.Art, Is.Not.Empty);
            foreach (var (id, art) in visor.Comp!.Art)
            {
                var marking = SProtoMan.Index(id);
                Assert.That(marking.MarkingCategory, Is.EqualTo(MarkingCategories.Snout));
                Assert.That(marking.Sprites.OfType<Robust.Shared.Utility.SpriteSpecifier.Rsi>().Select(sprite => sprite.RsiState),
                    Does.Contain(art.State), id.Id);
            }
        });
    }

    /// <summary>A Protogen comes with the default visor; this one is painted red.</summary>
    private Entity<WGProtogenVisorComponent> SpawnProtogen(TestMapData map)
    {
        var uid = SEntMan.SpawnAttachedTo("MobProtogen", map.GridCoords);
        SEntMan.System<HumanoidAppearanceSystem>().SetMarkingColor(uid, MarkingCategories.Snout, 0, new List<Color> { Color.Red });
        return (uid, SEntMan.GetComponent<WGProtogenVisorComponent>(uid));
    }
}

/// <summary>What a client draws on the visor.</summary>
[TestFixture]
[TestOf(typeof(Client._WG.RaceProtogen.WGProtogenVisorSystem))]
public sealed class VisorDrawTest : WolfmedGameTest
{
    private const string Layer = "ProtogenVisor-visor_protogen";

    [Test]
    public async Task ColoursTheScreenAndPutsItBack()
    {
        var map = await CreateTestMap();
        EntityUid protogen = default;

        await Server.WaitPost(() =>
        {
            protogen = SEntMan.SpawnAttachedTo("MobProtogen", map.GridCoords);
            SEntMan.System<HumanoidAppearanceSystem>().SetMarkingColor(protogen, MarkingCategories.Snout, 0, new List<Color> { Color.Red });
        });
        await Pair.RunTicksSync(10);

        var net = SEntMan.GetNetEntity(protogen);
        Assert.That(await Tint(net), Is.EqualTo(Color.Red));

        await Hold(protogen, "WGVisorCalm");
        var calm = await Tint(net);
        Assert.That(calm.G, Is.GreaterThan(calm.R), "the visor didn't take the mood's colour.");

        // Any other change to the character's looks rebuilds all its markings.
        await Server.WaitPost(() => SEntMan.System<SharedHumanoidAppearanceSystem>().SetSkinColor(protogen, Color.Blue, verify: false));
        await Pair.RunTicksSync(10);
        Assert.That(await Tint(net), Is.EqualTo(calm), "a rebuild of the markings lost the mood.");

        await RunSeconds(3.5f);
        await Hold(protogen, null);
        Assert.That(await Tint(net), Is.EqualTo(Color.Red), "the character's own colour didn't come back.");
    }

    private async Task Hold(EntityUid uid, string? mood)
    {
        await Server.WaitAssertion(() =>
        {
            var visor = SEntMan.GetComponent<WGProtogenVisorComponent>(uid);
            Assert.That(SEntMan.System<WGProtogenVisorSystem>().TryHold((uid, visor), mood), Is.True);
        });
        await Pair.RunTicksSync(10);
    }

    private async Task<Color> Tint(NetEntity net)
    {
        var tint = Color.White;
        await Client.WaitAssertion(() =>
        {
            Assert.That(CEntMan.TryGetEntity(net, out var uid), Is.True, "the client doesn't have the Protogen.");
            var sprite = CEntMan.GetComponent<SpriteComponent>(uid!.Value);
            Assert.That(CEntMan.System<SpriteSystem>().LayerMapTryGet((uid.Value, sprite), Layer, out var index, false), Is.True);
            tint = sprite[index].Color;
        });
        return tint;
    }
}
