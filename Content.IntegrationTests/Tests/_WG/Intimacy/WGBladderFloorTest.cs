#nullable enable
using System.Linq;
using Content.Client.Popups;
using Content.IntegrationTests.Tests._WG.Genitals;
using Content.Server._WG.Intimacy;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.MeridianTraits.Hemophage;
using Content.Shared.Chemistry.Components;
using Content.Shared.Tag;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using static Content.IntegrationTests.Tests._WG.Genitals.GenitalTestHelpers;

namespace Content.IntegrationTests.Tests._WG.Intimacy;

/// <summary>The floor option of the bladder simulation: where it works, what it says elsewhere, and the picture it leaves.</summary>
[TestFixture]
[TestOf(typeof(BladderSystem))]
public sealed class WGBladderFloorTest
{
    private static readonly ProtoId<TagPrototype> Hidden = "HideContextMenu";

    [Test]
    public async Task FloorOptionNeedsAFloor()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var em = server.EntMan;
        var cfg = server.CfgMan;
        var player = await GenitalConsentTestHelpers.AttachToNewBody(pair);
        var body = player.Body;
        var bladder = em.System<BladderSystem>();
        var transform = em.System<SharedTransformSystem>();
        var refusal = server.ResolveDependency<ILocalizationManager>().GetString("wg-bladder-no-floor");
        bool Refused() => client.System<PopupSystem>().WorldLabels.Any(label => label.Text == refusal);
        var flags = new[]
        {
            WolfgateCVars.IntimacyNsfwEnabled, WolfgateCVars.AnatomyEnabled, WolfgateCVars.IntimacyEnabled,
            WolfgateCVars.IntimacyClimaxEnabled, WolfgateCVars.IntimacyFluids, WolfgateCVars.IntimacyUrinationEnabled,
        };
        var before = flags.Select(flag => cfg.GetCVar(flag)).ToArray();

        try
        {
            await server.WaitPost(() =>
            {
                foreach (var flag in flags)
                    cfg.SetCVar(flag, true);
            });
            await GenitalConsentTestHelpers.SetPlayerConsent(pair, MasterToggle, "WGIntimacy", "WGIntimacyFluids", "WGUrination");

            // Over open space nothing is used up, and the player is told why.
            await server.WaitAssertion(() =>
            {
                var sip = new WGDrankEvent(body, new Solution("Water", 40), false);
                em.EventBus.RaiseLocalEvent(body, ref sip);
                Assert.That(em.GetComponent<WGBladderComponent>(body).Units, Is.EqualTo(40), "Precondition: there is something to release.");

                var here = transform.GetMapCoordinates(player.Map.Grid);
                transform.SetMapCoordinates(body, new MapCoordinates(here.Position + new System.Numerics.Vector2(5.5f, 0.5f), here.MapId));
                Assert.That(em.GetComponent<TransformComponent>(body).GridUid, Is.Null, "Precondition: the player floats in space.");
                Assert.That(bladder.Release(body, body), Is.Zero);
                Assert.That(em.GetComponent<WGBladderComponent>(body).Units, Is.EqualTo(40));
                Assert.That(bladder.Puddles, Is.Zero);
            });
            await GenitalConsentTestHelpers.WaitFor(pair, Refused, "the message that there is no floor");

            // Back on the deck it works, and what it leaves isn't something the right-click menu lists.
            await server.WaitAssertion(() =>
            {
                transform.SetCoordinates(body, player.Map.GridCoords);
                Assert.That(bladder.Release(body, body), Is.EqualTo(40));
                Assert.That(bladder.Puddles, Is.EqualTo(1));
            });
            EntityUid spot = default;
            await GenitalConsentTestHelpers.WaitFor(pair, () =>
            {
                spot = client.EntMan.AllEntities<MetaDataComponent>()
                    .FirstOrDefault(ent => ent.Comp.EntityPrototype?.ID == "WGPrivatePuddle").Owner;
                return spot.IsValid();
            }, "the wet spot");
            await client.WaitAssertion(() =>
                Assert.That(client.System<TagSystem>().HasTag(spot, Hidden), Is.True, "The nameless picture is listed in the right-click menu."));
        }
        finally
        {
            await server.WaitPost(() =>
            {
                for (var i = 0; i < flags.Length; i++)
                    cfg.SetCVar(flags[i], before[i]);
            });
        }

        await pair.CleanReturnAsync();
    }
}
