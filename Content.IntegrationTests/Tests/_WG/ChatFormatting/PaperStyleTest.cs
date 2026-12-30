#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Client.Paper.UI;
using Content.Shared._WG.ChatFormatting;
using Content.Shared.Paper;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.IntegrationTests.Tests._WG.ChatFormatting;

/// <summary>The paper window draws gradients and effects, and the editor keeps the text as typed.</summary>
[TestFixture]
[TestOf(typeof(WGPaperStyle))]
public sealed class PaperStyleTest
{
    private const string Typed = "[head=2]Menu[/head] [gradient=red,blue]soup[/gradient]";

    /// <summary>A written page shows the words without the tags, in a style tag of its own.</summary>
    [Test]
    public async Task PaperDrawsGradients()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        await pair.Client.WaitAssertion(() =>
        {
            var window = new PaperWindow();
            window.OpenCentered();
            window.Populate(new PaperComponent.PaperBoundUserInterfaceState(Typed, new List<StampDisplayInfo>()));

            var written = Find<RichTextLabel>(window, "WrittenTextLabel");
            Assert.Multiple(() =>
            {
                Assert.That(written.GetFormattedMessage()!.ToString(), Is.EqualTo("Menu soup"));
                Assert.That(written.GetFormattedMessage()!.Nodes.Any(node =>
                    node.Name == WGChatStyleWire.TagName && node.Attributes.ContainsKey(WGChatStyleWire.PaperAttribute)), Is.True);
            });

            window.Populate(new PaperComponent.PaperBoundUserInterfaceState(Typed, new List<StampDisplayInfo>(), PaperComponent.PaperAction.Write));
            Assert.That(Robust.Shared.Utility.Rope.Collapse(Find<TextEdit>(window, "Input").TextRope), Is.EqualTo(Typed), "The editor changed the text.");
            window.Close();
        });

        await pair.CleanReturnAsync();
    }

    private static T Find<T>(Control root, string name) where T : Control
    {
        var waiting = new Queue<Control>(new[] { root });
        while (waiting.TryDequeue(out var control))
        {
            if (control is T found && control.Name == name)
                return found;

            foreach (var child in control.Children)
            {
                waiting.Enqueue(child);
            }
        }

        throw new AssertionException($"No {typeof(T).Name} named {name}.");
    }
}
