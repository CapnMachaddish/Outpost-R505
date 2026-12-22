#nullable enable
using System.Linq;
using Content.Client._WG.Input;
using Content.Client.Gameplay;
using Content.Shared.Input;
using Robust.Client.Input;
using Robust.Client.State;
using Robust.Shared.Input;

namespace Content.IntegrationTests.Tests._WG.Input;

/// <summary>Actions bound to one key all run, whichever of them was bound last.</summary>
[TestFixture]
[TestOf(typeof(WGSharedKeys))]
public sealed class WGSharedKeysTest
{
    /// <summary>A key nothing uses by default.</summary>
    private const Keyboard.Key Shared = Keyboard.Key.Pause;

    [Test]
    public async Task LastBoundActionLeavesTheKeyToTheOthers([Values("ToggleStanding", "EditorRotateObject")] string last)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var client = pair.Client;
        await client.WaitPost(() => client.ResolveDependency<IStateManager>().RequestStateChange<GameplayState>());
        await pair.RunTicksSync(5);

        await client.WaitAssertion(() =>
        {
            var input = client.ResolveDependency<IInputManager>();
            var lastBound = new BoundKeyFunction(last);
            var key = new KeyEventArgs(Shared, false, false, false, false, false, 0);
            var context = input.Contexts.ActiveContext.Name;
            input.Contexts.SetActiveContext("human");

            try
            {
                Bind(input, ContentKeyFunctions.RotateObjectClockwise);
                Bind(input, lastBound);
                Assert.That(input.AllBindings.First(b => b.BaseKey == Shared).Function, Is.EqualTo(lastBound),
                    "The bind made last no longer runs first, so the test proves nothing.");

                input.KeyDown(key);
                Assert.That(input.DownKeyFunctions, Does.Contain(lastBound).And.Contain(ContentKeyFunctions.RotateObjectClockwise));
            }
            finally
            {
                input.KeyUp(key);
                input.ResetAllBindings();
                input.Contexts.SetActiveContext(context);
            }
        });

        await pair.CleanReturnAsync();
    }

    private static void Bind(IInputManager input, BoundKeyFunction function)
    {
        foreach (var binding in input.GetKeyBindings(function).ToArray())
        {
            input.RemoveBinding(binding);
        }

        input.RegisterBinding(new KeyBindingRegistration
        {
            Function = function,
            BaseKey = Shared,
            Type = KeyBindingType.State,
        });
    }
}