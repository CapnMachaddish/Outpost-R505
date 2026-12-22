#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client._WG.Cockpit;
using Content.Client._WG.Stylesheets;
using Content.Client._WG.ThrusterControl;
using Content.IntegrationTests.Tests._WG.CombatConsole;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.ThrusterControl;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.ThrusterControl;

/// <summary>The helm's Engines page with a hundred engines, in both console styles and at cockpit and window sizes.</summary>
[TestFixture]
[TestOf(typeof(WGEnginePage))]
public sealed class EnginePageTest
{
    private const int Engines = 100;
    private const int PerBank = 20;

    [Test]
    public async Task AHundredEnginesFoldFitAndSwitch()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        await pair.Client.WaitAssertion(() =>
        {
            var root = pair.Client.ResolveDependency<IUserInterfaceManager>().RootControl;
            var settings = pair.Client.ResolveDependency<IConfigurationManager>();
            var style = settings.GetCVar(WolfgateCVars.UiStyle);
            try
            {
                foreach (var skin in new[] { WolfgateSkins.Retro.Id, WolfgateSkins.Futurist.Id })
                // The narrowest MFD the cockpit lays out, and the page in the console window.
                foreach (var size in new[] { new Vector2(292, 420), new Vector2(1180, 760) })
                {
                    settings.SetCVar(WolfgateCVars.UiStyle, skin);
                    CheckPage(root, size, $"{skin}, {size}");
                }
            }
            finally
            {
                settings.SetCVar(WolfgateCVars.UiStyle, style);
            }
        });
        await pair.CleanReturnAsync();
    }

    private static void CheckPage(Control root, Vector2 size, string context)
    {
        var page = new WGEnginePage();
        root.AddChild(page);
        try
        {
            var requests = new List<(bool On, WGEngineBank? Bank, NetEntity? Engine)>();
            page.SwitchRequested += (on, bank, engine) => requests.Add((on, bank, engine));

            // Bank by remainder, so engine 1 is astern with no power and engine 6 astern and switched off.
            page.UpdateState(Enumerable.Range(0, Engines).Select(i => new WGEngineEntry(
                new NetEntity(i + 1), $"thruster {i + 1}", new Vector2i(i % 10 - 5, i / 10), (WGEngineBank) (i % 5),
                i switch { 0 => WGEngineState.NoPower, 5 => WGEngineState.Off, _ => WGEngineState.Running }, 1500f, 150f)).ToArray());
            Layout(page, size);

            Assert.That(Keys(page, "wg-engines-turn-off"), Is.Empty, $"{context}: a ship this big opens with its lists folded.");
            Assert.That(Texts(page), Does.Contain($"{Loc.GetString("wg-engines-count-no-power", ("count", 1))}, {Loc.GetString("wg-engines-count-off", ("count", 1))}"),
                $"{context}: a folded bank must still say what is wrong in it.");

            WGButtonTestInput.Click(Find(page, "EngineBankAstern"));
            Layout(page, size);
            Assert.That(Keys(page, "wg-engines-turn-off"), Has.Length.EqualTo(PerBank - 1), $"{context}: opening a bank lists its engines only.");
            Assert.That(Texts(page), Does.Contain(Loc.GetString("wg-engines-state-no-power")), context);

            foreach (var control in WGCockpitLease.Descendants(page).Where(control => control.VisibleInTree))
            {
                Assert.That(control.GlobalPosition.X + control.Width, Is.LessThanOrEqualTo(page.GlobalPosition.X + size.X + 1),
                    $"{context}: {control.GetType().Name} {control.Name} sticks out of the page.");
            }

            WGButtonTestInput.Click(Keys(page, "wg-engines-turn-on").Single());
            WGButtonTestInput.Click(Keys(page, "wg-engines-all-off").Single());
            Assert.That(requests, Is.EqualTo(new (bool, WGEngineBank?, NetEntity?)[] { (true, null, new NetEntity(6)), (false, null, null) }), context);

            page.UpdateState(Array.Empty<WGEngineEntry>());
            Layout(page, size);
            Assert.That(Texts(page), Does.Contain(Loc.GetString("wg-engines-none")), $"{context}: a console with no engines must say so.");
        }
        finally
        {
            page.Orphan();
        }
    }

    private static Button Find(Control page, string name) =>
        WGCockpitLease.Descendants(page).OfType<Button>().Single(button => button.Name == name);

    private static Button[] Keys(Control page, string text) =>
        WGCockpitLease.Descendants(page).OfType<Button>().Where(button => button.VisibleInTree && button.Text == Loc.GetString(text)).ToArray();

    private static string?[] Texts(Control page) =>
        WGCockpitLease.Descendants(page).OfType<Label>().Where(label => label.VisibleInTree).Select(label => label.Text).ToArray();

    private static void Layout(Control page, Vector2 size)
    {
        // Outside a UI frame nothing passes an opened list's change up to the page, so every control is laid out again.
        // A control still waiting for a measure ignores the first call and would keep its old layout without the second.
        foreach (var control in WGCockpitLease.Descendants(page).ToArray())
        {
            control.InvalidateMeasure();
            control.InvalidateArrange();
        }
        page.Measure(size);
        page.Arrange(UIBox2.FromDimensions(Vector2.Zero, size));
    }
}
