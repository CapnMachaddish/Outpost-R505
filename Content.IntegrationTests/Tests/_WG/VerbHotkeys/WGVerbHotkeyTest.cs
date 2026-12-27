#nullable enable
using Content.Client._WG.VerbHotkeys;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared._WG.VerbHotkeys;
using Content.Shared.Verbs;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.VerbHotkeys;

/// <summary>A verb hotkey runs the verb its slot names on the target, and the server lets it no more than once a second.</summary>
[TestFixture]
[TestOf(typeof(SharedWGVerbHotkeySystem))]
public sealed class WGVerbHotkeyTest : InteractionTest
{
    [Test]
    public async Task HotkeyRunsItsVerbOnce()
    {
        await SpawnTarget("Crowbar");
        await Server.WaitPost(() => SEntMan.EnsureComponent<WGVerbHotkeyTestComponent>(STarget!.Value));
        await Client.WaitPost(() => Client.CfgMan.SetCVar(WGVerbHotkeyCVars.Verbs, "\nhotkey test"));

        try
        {
            await Client.WaitPost(() =>
            {
                var hotkeys = Client.System<WGVerbHotkeySystem>();
                hotkeys.Press(1, CTarget!.Value);
                // The client waits by itself; a client that doesn't is held back by the server.
                CEntMan.RaisePredictiveEvent(new WGVerbHotkeyEvent(CEntMan.GetNetEntity(CTarget.Value), "Hotkey test"));
                CEntMan.RaisePredictiveEvent(new WGVerbHotkeyEvent(CEntMan.GetNetEntity(CTarget.Value), "Hotkey test"));
            });
            await RunTicks(5);
            Assert.That(Uses(), Is.EqualTo(1));

            await Task.Delay(1100);
            await Client.WaitPost(() => CEntMan.RaisePredictiveEvent(new WGVerbHotkeyEvent(CEntMan.GetNetEntity(CTarget!.Value), "No such verb")));
            await RunTicks(5);
            Assert.That(Uses(), Is.EqualTo(1), "A verb ran under another name.");
        }
        finally
        {
            await Client.WaitPost(() => Client.CfgMan.SetCVar(WGVerbHotkeyCVars.Verbs, string.Empty));
        }

        int Uses() => SEntMan.GetComponent<WGVerbHotkeyTestComponent>(STarget!.Value).Uses;
    }
}

/// <summary>Gives a test entity a verb that counts its uses.</summary>
public sealed class WGVerbHotkeyTestSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGVerbHotkeyTestComponent, GetVerbsEvent<InteractionVerb>>((_, comp, args) =>
            args.Verbs.Add(new InteractionVerb { Text = "Hotkey test", Act = () => comp.Uses++ }));
    }
}

/// <summary>Marks the test entity and counts how often its verb ran.</summary>
[RegisterComponent]
public sealed partial class WGVerbHotkeyTestComponent : Component
{
    public int Uses;
}
