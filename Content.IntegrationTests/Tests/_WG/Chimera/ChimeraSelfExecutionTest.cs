#nullable enable
using System.Linq;
using Content.Server._DV.Execution;
using Content.Server.NPC.HTN;
using Content.Shared._WG.Chimera;
using Content.Shared.Execution;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Verbs;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;

namespace Content.IntegrationTests.Tests._WG.Chimera;

/// <summary>Report 2901: a fleshbeast can't execute itself, with a tool or a gun, to get its old body back.</summary>
[TestFixture]
[TestOf(typeof(WGChimeraExecutionSystem))]
public sealed class ChimeraSelfExecutionTest
{
    private const string Fleshbeast = "MobLetoferolHorror";

    [TestCase("Crowbar")]
    [TestCase("WeaponPistolViper")]
    public async Task FleshbeastCantExecuteItself(string weaponProto)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        EntityUid beast = default, beastWeapon = default, human = default, humanWeapon = default;
        await server.WaitAssertion(() =>
        {
            (beast, beastWeapon) = Armed(Fleshbeast);
            (human, humanWeapon) = Armed("MobHuman");

            // It would claw the human while the guns get ready.
            entMan.RemoveComponent<HTNComponent>(beast);
        });

        // A gun just picked up can't fire at once, and Execute needs one that can.
        await pair.RunTicksSync(90);

        await server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(Offered(beast, beast), Is.False, "A fleshbeast is offered Execute on itself.");
                Assert.That(Starts(beast, beast, beastWeapon), Is.False, "A fleshbeast started executing itself.");
                Assert.That(Offered(human, human), Is.True, "A human is no longer offered Execute on themselves.");

                // Someone else can still finish off a helpless fleshbeast.
                server.System<MobStateSystem>().ChangeMobState(beast, MobState.Critical);
                Assert.That(Offered(beast, human), Is.True, "Nobody can execute a helpless fleshbeast any more.");
                Assert.That(Starts(beast, human, humanWeapon), Is.True, "Executing a helpless fleshbeast didn't start.");
            }
        });

        await pair.CleanReturnAsync();
        return;

        bool Offered(EntityUid victim, EntityUid attacker)
        {
            // On yourself the entry reads Suicide.
            var key = victim == attacker ? "wolfmed-execution-self-verb-name" : "execution-verb-name";
            var verbName = server.Resolve<ILocalizationManager>().GetString(key);
            return server.System<SharedVerbSystem>()
                .GetLocalVerbs(victim, attacker, typeof(UtilityVerb), force: true)
                .Any(verb => verb.Text == verbName);
        }

        (EntityUid User, EntityUid Weapon) Armed(string proto)
        {
            var user = entMan.SpawnAttachedTo(proto, map.GridCoords);
            var weapon = entMan.SpawnAttachedTo(weaponProto, map.GridCoords);
            Assert.That(server.System<SharedHandsSystem>().TryPickupAnyHand(user, weapon), Is.True,
                $"{proto} couldn't pick up {weaponProto}.");
            return (user, weapon);
        }

        // What a yes to the "are you sure?" window calls.
        bool Starts(EntityUid victim, EntityUid attacker, EntityUid weapon)
        {
            return entMan.TryGetComponent(weapon, out GunComponent? gun)
                ? server.System<ExecutionSystem>().StartConfirmedExecution((weapon, gun), victim, attacker)
                : server.System<SharedExecutionSystem>().StartConfirmedExecution(weapon, victim, attacker);
        }
    }
}
