#nullable enable
using System.Collections.Generic;
using System.Numerics;
using Content.Client.Message;
using Content.Client.Paper.UI;
using Content.Shared._WG.MarkupTags;
using Content.Shared.Paper;
using Robust.Client.UserInterface.Controls;

namespace Content.IntegrationTests.Tests._WG.MarkupTags;

/// <summary>Text with closing tags that close nothing is laid out like any other.</summary>
[TestFixture]
[TestOf(typeof(WGMarkupTags))]
public sealed class WGMarkupLayoutTest
{
    [TestCase("a[/color] b[/color] c")]
    [TestCase("[bold]a[/bold] b[/bold] c[/italic]")]
    [TestCase("[head]a[/head] [head]b[/head] c")]
    public async Task StrayClosingsAreLaidOut(string typed)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        await pair.Client.WaitAssertion(() =>
        {
            var space = new Vector2(400, 400);
            var label = new RichTextLabel();
            label.SetMarkupPermissive(typed);
            Assert.DoesNotThrow(() => label.Measure(space), "a label");
            Assert.That(label.GetFormattedMessage()!.ToString(), Is.EqualTo("a b c"), "The text changed.");

            var window = new PaperWindow();
            window.OpenCentered();
            window.Populate(new PaperComponent.PaperBoundUserInterfaceState(typed, new List<StampDisplayInfo>()));
            Assert.DoesNotThrow(() => window.Measure(space), "the paper window");
            window.Close();
        });

        await pair.CleanReturnAsync();
    }
}
