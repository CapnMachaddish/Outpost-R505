#nullable enable
using Content.IntegrationTests.Tests.Interaction;
using Content.Server.PowerCell;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Medical.CrewMonitoring;
using Content.Shared.Shuttles.BUIStates;
using Content.Shared.Verbs;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;

namespace Content.IntegrationTests.Tests._WG.RadarMenu;

/// <summary>
/// Activating a mass scanner or crew monitor that lies on the floor opens its screen, and it drains its cell only while
/// that is open.
/// </summary>
[TestFixture]
public sealed class MassScannerActivateTest : InteractionTest
{
    [TestCase("HandHeldMassScanner", RadarConsoleUiKey.Key)]
    [TestCase("HandheldCrewMonitor", CrewMonitoringUIKey.Key)]
    public async Task ActivatingAScannerOnTheFloorOpensItsScreen(string scanner, object key)
    {
        await SpawnTarget(scanner);
        var toggle = SEntMan.System<ItemToggleSystem>();
        Assert.That(toggle.IsActivated(STarget!.Value), Is.False);

        await Activate();
        await RunTicks(5);
        Assert.That(IsUiOpen((Enum) key), Is.True, "Activating the scanner didn't open its screen.");
        Assert.That(toggle.IsActivated(STarget.Value), Is.True, "The open scanner isn't switched on.");

        await Activate();
        await RunTicks(5);
        Assert.That(IsUiOpen((Enum) key), Is.False, "Activating it again didn't close the screen.");
        Assert.That(toggle.IsActivated(STarget.Value), Is.False, "The scanner still drains its battery with its screen closed.");
    }

    /// <summary>No verb switches it on without its screen, which would drain the cell with nobody looking.</summary>
    [TestCase("HandHeldMassScanner")]
    [TestCase("HandHeldMassScannerBorg")]
    [TestCase("HandheldCrewMonitor")]
    [TestCase("HandheldCrewMonitorEmpty")]
    public async Task NoVerbSwitchesItOnWithoutItsScreen(string scanner)
    {
        await SpawnTarget(scanner);
        await Server.WaitAssertion(() =>
        {
            var verbs = SEntMan.System<SharedVerbSystem>()
                .GetLocalVerbs(STarget!.Value, SPlayer, [typeof(ActivationVerb), typeof(AlternativeVerb)]);
            Assert.That(verbs, Has.Some.Matches<Verb>(verb => verb.Text == Loc.GetString("ui-verb-toggle-open")),
                "Precondition: the verb that opens the screen is missing.");
            Assert.That(verbs, Has.None.Matches<Verb>(verb => verb.Text == Loc.GetString("item-toggle-activate")));
        });
    }

    /// <summary>The cell loses charge while the screen is open, and none before or after.</summary>
    [TestCase("HandHeldMassScanner")]
    [TestCase("HandheldCrewMonitor")]
    public async Task ItDrainsOnlyWhileItsScreenIsOpen(string scanner)
    {
        await SpawnTarget(scanner);
        var full = Charge();
        await RunSeconds(3);
        Assert.That(Charge(), Is.EqualTo(full), "An unused scanner drained its cell.");

        await Activate();
        await RunSeconds(3);
        Assert.That(Charge(), Is.LessThan(full), "An open scanner used no power.");

        await Activate();
        await RunTicks(5);
        var closed = Charge();
        await RunSeconds(3);
        Assert.That(Charge(), Is.EqualTo(closed), "A closed scanner went on draining its cell.");
    }

    private float Charge()
    {
        Assert.That(SEntMan.System<PowerCellSystem>().TryGetBatteryFromSlot(STarget!.Value, out var battery), Is.True);
        return battery!.CurrentCharge;
    }
}
