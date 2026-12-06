#nullable enable
using Content.Client._WG.CharacterPreview;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.CharacterPreview;

/// <summary>
/// The lobby spinner follows a drag, coasts after a fling and rests on a whole quarter turn, and a fast fling always
/// rests facing south.
/// </summary>
[TestFixture]
[TestOf(typeof(WGLobbySpinner))]
public sealed class LobbySpinnerTest
{
    private const float Frame = 1f / 60f;

    private static void Run(WGLobbySpinner spinner, float seconds)
    {
        for (var t = 0f; t < seconds; t += Frame)
            spinner.Step(Frame);
    }

    /// <summary>Drags at a steady speed for a few frames, then lets go.</summary>
    private static void Fling(WGLobbySpinner spinner, float quartersPerSecond)
    {
        spinner.BeginDrag();
        for (var i = 0; i < 12; i++)
        {
            spinner.Drag(quartersPerSecond * Frame * WGLobbySpinner.TurnDistance);
            spinner.Step(Frame);
        }

        spinner.Release(quartersPerSecond);
    }

    [Test]
    public async Task DragFlingAndSettle()
    {
        await using var pair = await PoolManager.GetServerClient();
        var client = pair.Client;

        await client.WaitAssertion(() =>
        {
            var spinner = new WGLobbySpinner();
            var view = new SpriteView();
            spinner.AddChild(view);

            // A slow drag one quarter to the right and a still release: the character faces east.
            spinner.BeginDrag();
            spinner.Drag(WGLobbySpinner.TurnDistance);
            spinner.Step(Frame);
            spinner.Release(0);
            Assert.That(spinner.Heading, Is.EqualTo(1f));
            Assert.That(view.OverrideDirection, Is.EqualTo(Direction.East));

            // A gentle fling coasts on, then rests on a whole quarter turn.
            Fling(spinner, 2f);
            Run(spinner, 6f);
            Assert.That(spinner.Heading, Is.EqualTo(MathF.Round(spinner.Heading)), "Rests on a whole quarter.");
            Assert.That(spinner.Heading, Is.GreaterThan(1f + 12 * Frame * 2f), "Coasts past where the drag ended.");

            // Fast flings, either way, always end facing the player.
            foreach (var speed in new[] { 12f, -20f, 29f })
            {
                Fling(spinner, speed);
                Run(spinner, 10f);
                Assert.That(view.OverrideDirection, Is.EqualTo(Direction.South), $"A fling at {speed} ends facing south.");
                Assert.That(((int) spinner.Heading % 4 + 4) % 4, Is.EqualTo(0));
            }
        });

        await pair.CleanReturnAsync();
    }
}
