#nullable enable
using Content.IntegrationTests.Pair;
using Content.Server._WG.RaceDiona;
using Content.Shared._WG.RaceDiona;
using Content.Shared.Chat;
using Content.Shared.Damage;
using Content.Shared.Disposal.Components;
using Content.Shared.Disposal.Unit;
using Content.Shared.Interaction.Events;
using Content.Shared.Stunnable;
using Content.Shared.Verbs;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.RaceDiona;

/// <summary>A nymph talks out of a machine, touches nothing in there, and always comes out again.</summary>
[TestFixture]
[TestOf(typeof(WGNymphMachineSystem))]
public sealed class NymphMachineTest
{
    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: WGSentNymph
  id: WGTestMachineNymph
  components:
  - type: WGMachineClimber
    climbTime: 0.5
    shakeTime: 0.5
";

    [Test]
    public async Task TalksUntilItIsShakenOut()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var (nymph, machine) = await Climb(pair, "VendingMachineSnack");
        EntityUid pen = default;
        EntityUid human = default;

        await server.WaitAssertion(() =>
        {
            var said = new TransformSpeakerNameEvent(nymph, "a nymph");
            entMan.EventBus.RaiseLocalEvent(nymph, said);
            Assert.That(said.VoiceName, Does.Contain(entMan.GetComponent<MetaDataComponent>(machine).EntityName));
            Assert.That(said.VoiceName, Is.Not.EqualTo(entMan.GetComponent<MetaDataComponent>(machine).EntityName), "nothing gives it away");

            var touch = new InteractionAttemptEvent(nymph, machine);
            entMan.EventBus.RaiseLocalEvent(nymph, ref touch);
            Assert.That(touch.Cancelled, Is.True, "it can work the machine from inside");

            // What it carried in goes out to the customer, not into the machine.
            var containers = entMan.System<SharedContainerSystem>();
            pen = entMan.SpawnAttachedTo("Pen", entMan.GetComponent<TransformComponent>(machine).Coordinates);
            var mouth = containers.EnsureContainer<ContainerSlot>(nymph, WGSentNymphComponent.Mouth);
            Assert.That(containers.Insert(pen, mouth), Is.True);
            entMan.EventBus.RaiseLocalEvent(nymph, new WGNymphDropActionEvent());
            Assert.That(containers.IsEntityInContainer(pen), Is.False);
            Assert.That(containers.IsEntityInContainer(nymph), Is.True, "it came out with the pen");

            human = entMan.SpawnAttachedTo("MobHuman", entMan.GetComponent<TransformComponent>(pen).Coordinates);
            DionaTestKit.Protect(entMan, human);
            DionaTestKit.Click<Verb>(entMan, human, machine, "wg-diona-machine-verb-shake");
        });
        await pair.RunSeconds(1);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGInMachineComponent>(nymph), Is.False, "still in there");
            Assert.That(entMan.HasComponent<WGHauntedMachineComponent>(machine), Is.False);
            Assert.That(entMan.System<SharedContainerSystem>().IsEntityInContainer(nymph), Is.False);
            Assert.That(entMan.HasComponent<StunnedComponent>(nymph), Is.True, "not dazed");
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>A machine that is destroyed lets it go, and so does one it dies in.</summary>
    [Test]
    public async Task NobodyIsLostWithTheMachine()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var (nymph, machine) = await Climb(pair, "VendingMachineSnack");

        await server.WaitPost(() => entMan.DeleteEntity(machine));
        await pair.RunTicksSync(2);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.Deleted(nymph), Is.False, "went with the machine");
            Assert.That(entMan.HasComponent<WGInMachineComponent>(nymph), Is.False);
        });

        var (other, second) = await Climb(pair, "VendingMachineSnack");
        await server.WaitPost(() =>
        {
            var hurt = new DamageSpecifier();
            hurt.DamageDict["Blunt"] = 40;
            entMan.System<DamageableSystem>().TryChangeDamage(other, hurt, ignoreResistances: true);
        });
        await pair.RunTicksSync(2);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGHauntedMachineComponent>(second), Is.False, "a dead nymph still talks");
            entMan.DeleteEntity(second);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>In a disposal unit it lies with the rubbish, so whoever empties or flushes it moves the nymph too.</summary>
    [Test]
    public async Task LiesInTheDisposalUnitItself()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var (nymph, machine) = await Climb(pair, "DisposalUnit");

        await server.WaitAssertion(() =>
        {
            var unit = entMan.GetComponent<DisposalUnitComponent>(machine);
            Assert.That(unit.Container.Contains(nymph), Is.True);
            Assert.That(unit.NextFlush, Is.Null, "it flushes itself away");
            entMan.System<SharedDisposalUnitSystem>().TryEjectContents(machine, unit);
            Assert.That(entMan.HasComponent<WGInMachineComponent>(nymph), Is.False);
            Assert.That(entMan.HasComponent<WGHauntedMachineComponent>(machine), Is.False);

            // A locker is no machine.
            var locker = entMan.SpawnAttachedTo("LockerSteel", entMan.GetComponent<TransformComponent>(machine).Coordinates);
            var climber = (nymph, entMan.GetComponent<WGMachineClimberComponent>(nymph));
            Assert.That(entMan.System<WGNymphMachineSystem>().TryClimb(climber, locker), Is.False);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>A nymph that has climbed into a machine.</summary>
    private static async Task<(EntityUid Nymph, EntityUid Machine)> Climb(TestPair pair, string prototype)
    {
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid nymph = default;
        EntityUid machine = default;
        await server.WaitAssertion(() =>
        {
            DionaTestKit.LayFloor(entMan, server.ResolveDependency<ITileDefinitionManager>(), map.Grid, "Plating");
            machine = entMan.SpawnAttachedTo(prototype, DionaTestKit.At(map.Grid, 3, 3));
            nymph = entMan.SpawnAttachedTo("WGTestMachineNymph", DionaTestKit.At(map.Grid, 3, 2));
            DionaTestKit.Protect(entMan, nymph);
            DionaTestKit.Click<InnateVerb>(entMan, nymph, machine, "wg-diona-machine-verb-climb");
        });
        await pair.RunSeconds(1);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGInMachineComponent>(nymph), Is.True, "didn't climb in");
            Assert.That(entMan.GetComponent<WGHauntedMachineComponent>(machine).Nymph, Is.EqualTo(nymph));
        });
        return (nymph, machine);
    }
}