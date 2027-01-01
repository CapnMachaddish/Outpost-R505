using System.Linq;
using Content.IntegrationTests.Tests._WG.Wolfmed.Scenarios;
using Content.Shared._WG.Wolfmed.Consciousness;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Verbs;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;

namespace Content.IntegrationTests.Tests._WG.Wolfmed;

/// <summary>A weapon used on yourself offers Suicide, never Execute; on somebody helpless it still offers Execute.</summary>
[TestFixture]
public sealed class WolfmedSuicideVerbTest
{
    [TestCase("KitchenKnife")]
    [TestCase("WeaponPistolViper")]
    public async Task OwnHolderReadsSuicide(string weaponId)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid holder = default, helpless = default;

        await server.WaitAssertion(() =>
        {
            new WolfmedScenario(entMan).SetAir(map.MapUid, true);
            holder = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            helpless = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var weapon = entMan.SpawnAttachedTo(weaponId, map.GridCoords);
            Assert.That(entMan.System<SharedHandsSystem>().TryPickupAnyHand(holder, weapon), Is.True);
            if (entMan.TryGetComponent(weapon, out ChamberMagazineAmmoProviderComponent chamber))
                entMan.System<SharedGunSystem>().SetBoltClosed(weapon, chamber, true);
        });
        // A gun just taken in hand offers no verb until it can fire.
        await pair.RunSeconds(3);

        await server.WaitAssertion(() =>
        {
            var loc = server.ResolveDependency<ILocalizationManager>();
            // Set here because the consciousness system takes it off a healthy body.
            entMan.EnsureComponent<WolfmedDownedComponent>(helpless);
            var execute = loc.GetString("execution-verb-name");
            Assert.Multiple(() =>
            {
                Assert.That(Verbs(entMan, holder, holder), Does.Contain("Suicide").And.Not.Contain(execute));
                Assert.That(Verbs(entMan, helpless, holder), Does.Contain(execute).And.Not.Contain("Suicide"));
            });
            entMan.DeleteEntity(holder);
            entMan.DeleteEntity(helpless);
        });

        await pair.CleanReturnAsync();
    }

    private static string[] Verbs(IEntityManager entMan, EntityUid target, EntityUid user)
    {
        return entMan.System<SharedVerbSystem>().GetLocalVerbs(target, user, typeof(UtilityVerb), force: true)
            .Select(verb => verb.Text).ToArray();
    }
}
