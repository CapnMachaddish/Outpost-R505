using System.Linq;
using Content.Shared._WG.ChatFormatting;
using Content.Shared._WG.ChatInput;
using NUnit.Framework;

namespace Content.Tests._WG.ChatFormatting;

/// <summary>The composer's style buttons wrap, change and take off tags, and saved palettes read back as written.</summary>
[TestFixture]
[TestOf(typeof(WGChatStyleEdit))]
public sealed class WGChatStyleEditTest
{
    /// <summary>Splits text with the selection marked as {selected} into the text and the selection's ends.</summary>
    private static (string Text, int Start, int End) Read(string marked)
    {
        var start = marked.IndexOf('{');
        var end = marked.IndexOf('}') - 1;
        return (marked.Replace("{", "").Replace("}", ""), start, end);
    }

    private static string Show(WGChatFormatResult result)
    {
        return result.Text.Insert(result.SelectionEnd, "}").Insert(result.SelectionStart, "{");
    }

    [Test]
    [TestCase("say {hello} now", "say [color=red]{hello}[/color] now", "a plain selection")]
    [TestCase("say{ hello }now", "say [color=red]{hello}[/color] now", "spaces stay outside")]
    [TestCase("say {}", "say [color=red]{}[/color]", "nothing selected")]
    [TestCase("say [color=red]{hello}[/color]", "say {hello}", "the same colour comes off")]
    [TestCase("say {[color=red]hello[/color]}", "say {hello}", "with its tags selected")]
    [TestCase("say [color=blue]{hello}[/color]", "say [color=red]{hello}[/color]", "another colour is changed")]
    [TestCase("[gradient=red,blue]{hello}[/gradient]", "[color=red]{hello}[/color]", "a gradient is a colour too")]
    [TestCase("[color=blue][shake]{hello}[/shake][/color]", "[color=red][shake]{hello}[/shake][/color]", "the motion between stays")]
    [TestCase("[wave]{hello}[/wave]", "[wave][color=red]{hello}[/color][/wave]", "a motion doesn't count as a colour")]
    [TestCase("[color=blue]a {b} c[/color]", "[color=blue]a [color=red]{b}[/color] c[/color]", "part of a colour nests")]
    [TestCase("{a [color=blue]b[/color] c}", "[color=red]{a b c}[/color]", "colours inside give way")]
    [TestCase("[color=blue]a {b[/color] c}", "[color=blue]a [/color][color=red]{b c}[/color]", "a colour that ends inside ends before")]
    [TestCase("{a [color=blue]b} c[/color]", "[color=red]{a b}[/color][color=blue] c[/color]", "one that starts inside starts after")]
    public void AColorGoesOnTheSelection(string before, string after, string reason)
    {
        var (text, start, end) = Read(before);
        Assert.That(Show(WGChatStyleEdit.Toggle(text, start, end, WGChatStyle.ColorTag, "red")), Is.EqualTo(after), reason);
    }

    [Test]
    [TestCase("{hello}", "[shake]{hello}[/shake]", "on")]
    [TestCase("[shake]{hello}[/shake]", "{hello}", "off")]
    [TestCase("[wave]{hello}[/wave]", "[shake]{hello}[/shake]", "in place of another")]
    [TestCase("[shake]a {b} c[/shake]", "[shake]a [/shake]{b}[shake] c[/shake]", "off part of a longer stretch")]
    [TestCase("[rainbow]{hello}[/rainbow]", "[rainbow][shake]{hello}[/shake][/rainbow]", "with the rainbow, which is a colour")]
    public void AnEffectGoesOnTheSelection(string before, string after, string reason)
    {
        var (text, start, end) = Read(before);
        Assert.That(Show(WGChatStyleEdit.Toggle(text, start, end, WGChatStyle.ShakeTag)), Is.EqualTo(after), reason);
    }

    [Test]
    [TestCase("[gradient=red,blue]{hello}[/gradient]", "{hello}", "around it")]
    [TestCase("{a [color=red]b[/color] [shake]c[/shake]}", "{a b [shake]c[/shake]}", "inside it")]
    [TestCase("{hello}", "{hello}", "none there")]
    [TestCase("[color=red]{hello} world[/color]", "{hello}[color=red] world[/color]", "the start of a stretch")]
    [TestCase("[color=red]hello {world}[/color]", "[color=red]hello [/color]{world}", "the end of a stretch")]
    [TestCase("[color=red]a {b} c[/color]", "[color=red]a [/color]{b}[color=red] c[/color]", "the middle of a stretch")]
    [TestCase("[color=red]a [color=blue]b {c} d[/color] e[/color]", "[color=red]a [color=blue]b [/color][/color]{c}[color=red][color=blue] d[/color] e[/color]", "the middle of two")]
    [TestCase("[color=red]a {b[/color] c}", "[color=red]a [/color]{b c}", "a stretch that ends inside")]
    [TestCase("[color=red]a {b}", "[color=red]a [/color]{b}", "a tag that was never closed")]
    [TestCase("[color=red]a{} b[/color]", "[color=red]a{} b[/color]", "nothing selected")]
    public void ColorsComeOff(string before, string after, string reason)
    {
        var (text, start, end) = Read(before);
        Assert.That(Show(WGChatStyleEdit.Remove(text, start, end, colors: true)), Is.EqualTo(after), reason);
    }

    [Test]
    public void PalettesReadBackAsWritten()
    {
        var palettes = new[] { new WGChatPalette("Ember", new[] { 0xFF4000, 0xFFC040 }), new WGChatPalette("Deep sea", new[] { 0x0040FF }) };
        var back = WGChatPalette.ReadAll(WGChatPalette.WriteAll(palettes));
        Assert.Multiple(() =>
        {
            Assert.That(back.Select(p => p.Name), Is.EqualTo(new[] { "Ember", "Deep sea" }));
            Assert.That(back[0].Colors, Is.EqualTo(palettes[0].Colors));
            Assert.That(back[1].Colors, Is.EqualTo(palettes[1].Colors));
        });
    }

    [Test]
    public void PastedPalettesAreChecked()
    {
        var back = WGChatPalette.ReadAll("nonsense\nA: red, #00f\r\n: red\nB: notacolor\nC: " + string.Join(",", Enumerable.Repeat("red", 9)) + "\nA: green");
        Assert.Multiple(() =>
        {
            Assert.That(back.Select(p => p.Name), Is.EqualTo(new[] { "A" }));
            Assert.That(back[0].Colors, Has.Length.EqualTo(1), "The later palette of a name replaces the first.");
            Assert.That(WGChatPalette.ReadAll(string.Join("\n", Enumerable.Range(0, 40).Select(i => $"P{i}: red"))), Has.Count.EqualTo(WGChatPalette.MaxPalettes));
            Assert.That(WGChatPalette.CleanName("  a:b\tc" + new string('d', 40)), Has.Length.EqualTo(WGChatPalette.MaxNameLength));
        });
    }
}
