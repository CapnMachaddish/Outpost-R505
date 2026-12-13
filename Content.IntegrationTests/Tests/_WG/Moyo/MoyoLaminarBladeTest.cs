#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Client._WG.Gags;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared._WG.Gags;
using Content.Shared._WG.MeleeCombat;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Humanoid;
using Content.Shared.Inventory;
using Content.Shared.Preferences.Loadouts;
using Content.Shared.Roles;
using Content.Shared.Station;
using Content.Shared.Storage;
using Content.Shared.Wieldable;
using Content.Shared.Wieldable.Components;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Moyo;

/// <summary>
/// The laminar cartel blade (2026-12-09): its glow is drawn unshaded in its colour in hand, wielded and on the back, and
/// follows a recolour; its melee marks take the glow while a stock blade keeps the mode colours; and the colour picked
/// for it in the loadout reaches the blade packed in the bag.
/// </summary>
[TestOf(typeof(WGGlowPartnerLayersSystem))]
public sealed class MoyoLaminarBladeTest : InteractionTest
{
    private const string Blade = "WGMoyoLaminarBlade";
    private const string BladeLoadout = "WGLoadoutMoyoLaminarBlade";
    private static readonly Color Violet = Color.FromHex("#a855f7");
    private static readonly Color Picked = Color.FromHex("#22d3ee");

    protected override string PlayerPrototype => "WGMobMoyo";

    /// <summary>On a spawned Moyo, as the test player has one hand and can't wield.</summary>
    [Test]
    public async Task GlowFollowsTheBladeTest()
    {
        var moyo = ToServer(await SpawnTarget("WGMobMoyo"));
        var blade = ToServer(await SpawnTarget(Blade));
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(moyo, blade, checkActionBlocker: false, animate: false),
                "The Moyo can't pick the blade up."));
        await RunTicks(5);
        await Client.WaitAssertion(() => AssertGlow(ToClient(moyo), Violet, "inhand-left-glow-c1", "inhand-right-glow-c1"));

        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.System<SharedWieldableSystem>().TryWield(blade, SEntMan.GetComponent<WieldableComponent>(blade), moyo),
                "The blade can't be wielded."));
        await RunTicks(5);
        await Client.WaitAssertion(() => AssertGlow(ToClient(moyo), Violet, "wielded-inhand-left-glow-c1", "wielded-inhand-right-glow-c1"));

        await Server.WaitAssertion(() =>
        {
            SEntMan.System<SharedWieldableSystem>().TryUnwield(blade, SEntMan.GetComponent<WieldableComponent>(blade), moyo);
            Assert.That(SEntMan.System<InventorySystem>().TryEquip(moyo, blade, "back", force: true), "The blade doesn't go on the back.");
        });
        await RunTicks(5);
        await Client.WaitAssertion(() => AssertGlow(ToClient(moyo), Violet, "equipped-BACKPACK-glow-c1"));

        await Server.WaitPost(() => SEntMan.System<SharedWGGagsSystem>().SetColors(blade, new List<Color> { Picked }));
        await RunTicks(5);
        await Client.WaitAssertion(() => AssertGlow(ToClient(moyo), Picked, "equipped-BACKPACK-glow-c1"));
    }

    /// <summary>
    /// Worn on the back or in suit storage, the blade draws under the tail and over the body (playtest of 2026-12-09:
    /// in suit storage, which bodies have no layer for, it drew over the tail).
    /// </summary>
    [TestCase("back", "equipped-BACKPACK")]
    [TestCase("suitstorage", "equipped-SUITSTORAGE")]
    public async Task BladeOnTheBackIsUnderTheTailTest(string slot, string state)
    {
        var moyo = ToServer(await SpawnTarget("WGMobMoyo"));
        var blade = ToServer(await SpawnTarget(Blade));
        await Server.WaitAssertion(() =>
        {
            SEntMan.System<SharedHumanoidAppearanceSystem>().AddMarking(moyo, "WGMoyoTail", Color.White);
            Assert.That(SEntMan.System<InventorySystem>().TryEquip(moyo, blade, slot, force: true), $"The blade doesn't go in {slot}.");
        });
        await RunTicks(5);
        await Client.WaitAssertion(() =>
        {
            var layers = CEntMan.GetComponent<SpriteComponent>(ToClient(moyo)).AllLayers
                .Select(l => (l as SpriteComponent.Layer)?.State.Name).ToList();
            var tail = layers.IndexOf("tail_FRONT");
            Assert.Multiple(() =>
            {
                Assert.That(tail, Is.GreaterThanOrEqualTo(0), "The tail isn't drawn.");
                Assert.That(layers.IndexOf(state), Is.InRange(layers.IndexOf("torso_m") + 1, tail - 1),
                    $"In {slot} the blade isn't between the body and the tail.");
                Assert.That(layers.IndexOf(state + "-glow-c1"), Is.InRange(layers.IndexOf("torso_m") + 1, tail - 1),
                    $"In {slot} the blade's glow isn't between the body and the tail.");
            });
        });
    }

    [Test]
    public async Task MeleeMarksTakeTheGlowTest()
    {
        var blade = ToServer(await PlaceInHands(Blade));
        var machete = ToServer(await SpawnTarget("Machete"));
        await Server.WaitAssertion(() =>
        {
            var combat = SEntMan.System<WGMeleeCombatSystem>();
            var mode = combat.CurrentMode(SPlayer, blade);
            Assert.Multiple(() =>
            {
                Assert.That(combat.TryGlowColor(blade, out var glow) && glow == Violet, "The blade's marks don't take its glow.");
                Assert.That(combat.DisplayColor(blade, mode), Is.EqualTo(Violet));
                Assert.That(combat.TryGlowColor(machete, out _), Is.False, "A machete's marks took a glow.");
                Assert.That(combat.DisplayColor(machete, mode), Is.EqualTo(mode.Color), "A machete lost its mode colour.");
            });
        });
    }

    /// <summary>The colour picked for the blade's loadout, which packs it in the bag, is on the blade in the bag.</summary>
    [Test]
    public async Task LoadoutColourReachesThePackedBladeTest()
    {
        await Server.WaitAssertion(() =>
        {
            var gags = SEntMan.System<SharedWGGagsSystem>();
            Assert.That(gags.ColorableItem(ProtoMan.Index<LoadoutPrototype>(BladeLoadout))?.Id, Is.EqualTo(Blade),
                "The loadout window offers no colours for the blade.");

            var (group, role) = FindGroup();
            var loadout = new RoleLoadout(role.ID);
            loadout.SelectedLoadouts[group] = new List<Loadout> { new() { Prototype = BladeLoadout } };
            loadout.SetWGGagsColors(group, BladeLoadout, new List<Color> { Picked });

            var inventory = SEntMan.System<InventorySystem>();
            var mob = SEntMan.SpawnEntity("MobHuman", SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates);
            Assert.That(inventory.TryEquip(mob, SEntMan.SpawnEntity("ClothingBackpack", SEntMan.GetComponent<TransformComponent>(mob).Coordinates), "back", force: true));
            SEntMan.System<SharedStationSpawningSystem>().EquipRoleLoadout(mob, loadout, role);

            Assert.That(inventory.TryGetSlotEntity(mob, "back", out var bag), "The mob lost its bag.");
            var packed = SEntMan.GetComponent<StorageComponent>(bag!.Value).Container.ContainedEntities
                .FirstOrDefault(e => SEntMan.GetComponent<MetaDataComponent>(e).EntityPrototype?.ID == Blade);
            Assert.That(packed, Is.Not.EqualTo(default(EntityUid)), "The loadout didn't pack the blade.");
            Assert.That(SEntMan.GetComponent<WGGagsComponent>(packed).Colors[0], Is.EqualTo(Picked), "The picked colour didn't reach the packed blade.");
        });
    }

    private (ProtoId<LoadoutGroupPrototype>, RoleLoadoutPrototype) FindGroup()
    {
        foreach (var role in ProtoMan.EnumeratePrototypes<RoleLoadoutPrototype>().OrderBy(r => r.ID))
        {
            foreach (var group in role.Groups)
            {
                if (ProtoMan.Index(group).Loadouts.Contains(BladeLoadout))
                    return (group, role);
            }
        }

        Assert.Fail("No role offers the laminar cartel blade.");
        throw new System.InvalidOperationException();
    }

    /// <summary>A layer of the body's sprite in one of the glow states, unshaded and in the colour.</summary>
    private void AssertGlow(EntityUid body, Color color, params string[] states)
    {
        var sprite = CEntMan.GetComponent<SpriteComponent>(body);
        var glow = sprite.AllLayers.OfType<SpriteComponent.Layer>().FirstOrDefault(l => l.State.Name is { } name && states.Contains(name));
        Assert.That(glow, Is.Not.Null, $"No {string.Join(" or ", states)} layer is drawn.");
        Assert.Multiple(() =>
        {
            Assert.That(glow!.ShaderPrototype?.Id, Is.EqualTo("unshaded"), "The glow isn't unshaded.");
            Assert.That(glow.Color, Is.EqualTo(color), "The glow isn't in the blade's colour.");
        });
    }
}
