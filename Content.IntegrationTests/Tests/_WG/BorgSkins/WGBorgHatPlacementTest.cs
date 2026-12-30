#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Client.Inventory;
using Content.Server.Station.Systems;
using Content.Shared._WG.BorgSkins;
using Content.Shared.Inventory;
using Content.Shared.Preferences;
using Content.Shared.Preferences.Loadouts;
using Content.Shared.Roles;
using Content.Shared.Silicons.Borgs.Components;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.BorgSkins;

/// <summary>A hat put on before the cyborg had a type moves to where the picked type and skin wear it.</summary>
[TestFixture]
[TestOf(typeof(WGBorgSkinSlotsSystem))]
public sealed class WGBorgHatPlacementTest
{
    private static readonly ProtoId<LoadoutGroupPrototype> Hats = "WGBorgHat";
    private const string Cone = "ContractorClothingHeadHatCone";

    // The heights are the head slot's in the borg, borgShort and WGBorgZoomba inventory templates.
    private const float Untyped = -0.09375f;

    [TestCase("generic_default", "borgShort", -0.1875f)]
    [TestCase("WGBorgSkinStandardZoomba", "WGBorgZoomba", -0.375f)]
    public async Task AWornHatMovesWithTheSkin(string subtype, string template, float height)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var map = await pair.CreateTestMap();
        EntityUid borg = default;
        NetEntity netBorg = default;

        await server.WaitAssertion(() =>
        {
            var loadout = new RoleLoadout("JobBorg");
            loadout.SelectedLoadouts[Hats] = new List<Loadout> { new() { Prototype = Cone } };
            var profile = HumanoidCharacterProfile.DefaultWithSpecies("Human").WithLoadout(loadout);
            borg = server.EntMan.System<StationSpawningSystem>()
                .SpawnPlayerMob(map.GridCoords, new ProtoId<JobPrototype>("Borg"), profile, null);
            netBorg = server.EntMan.GetNetEntity(borg);
            server.PlayerMan.SetAttachedEntity(pair.Player!, borg);
        });

        // How high the client draws the hat over the chassis, or null while it draws none.
        float? HatHeight()
        {
            var seen = client.EntMan.GetEntity(netBorg);
            if (!client.EntMan.TryGetComponent(seen, out SpriteComponent? sprite)
                || !client.EntMan.TryGetComponent(seen, out InventorySlotsComponent? slots)
                || !slots.VisualLayerKeys.TryGetValue("head", out var keys)
                || keys.Count == 0
                || !client.System<SpriteSystem>().TryGetLayer((seen, sprite), keys.First(), out var layer, false))
                return null;

            return layer.Offset.Y;
        }

        // The cyborg, or its new slots, has to reach the client before the hat is drawn there.
        async Task WaitForHat(float wanted)
        {
            float? drawn = null;
            for (var tick = 0; tick < pair.SecondsToTicks(10f) && drawn != wanted; tick++)
            {
                await pair.RunTicksSync(1);
                await client.WaitPost(() => drawn = HatHeight());
            }
        }

        await WaitForHat(Untyped);
        await client.WaitAssertion(() => Assert.That(HatHeight(), Is.EqualTo(Untyped), "The hat was never drawn on the untyped chassis."));

        await server.WaitAssertion(() =>
        {
            server.EntMan.EventBus.RaiseLocalEvent(borg, new BorgSelectTypeMessage("generic", subtype)
            {
                Actor = borg,
                UiKey = BorgSwitchableTypeUiKey.SelectBorgType,
            });
            Assert.That(server.EntMan.GetComponent<InventoryComponent>(borg).TemplateId, Is.EqualTo(template));
        });

        await WaitForHat(height);
        await client.WaitAssertion(() => Assert.That(HatHeight(), Is.EqualTo(height), "The worn hat never moved with the slot."));

        await pair.CleanReturnAsync();
    }
}
