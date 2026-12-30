using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Content.Client.Harness.Protocol;
using NUnit.Framework;

namespace Content.Tests._WG.Harness;

[TestFixture]
[TestOf(typeof(UiSelector))]
public sealed class HarnessProtocolTest
{
    // A window with a Join button (its label inside it), a disabled Join Later button, and two rows named Row.
    private static List<UiNode> Tree()
    {
        var root = Node("0", "WindowRoot");
        var window = Node("0.0", "OptionsMenu", text: "Options", types: ["OptionsMenu", "DefaultWindow", "BaseWindow"]);
        root.Children.Add(window);

        var join = Node("0.0.0", "FancyButton", "JoinButton", "Join", types: ["FancyButton", "Button", "BaseButton"]);
        join.Children.Add(Node("0.0.0.0", "Label", text: "Join", folded: true));
        window.Children.Add(join);
        window.Children.Add(Node("0.0.1", "Button", "LaterButton", "Join Later", types: ["Button", "BaseButton"], disabled: true));
        window.Children.Add(Node("0.0.2", "Label", "Row", "Speed > 3"));
        window.Children.Add(Node("0.0.3", "Label", "Row", "Second"));
        root.Children.Add(Node("0.1", "Label", text: "Second"));
        return [root];
    }

    private static UiNode Node(string path, string type, string name = null, string text = null, string[] types = null,
        bool disabled = false, bool folded = false)
    {
        return new UiNode
        {
            Id = "9" + path.Replace(".", ""),
            Path = path,
            Type = type,
            Types = types ?? [type],
            Name = name,
            Text = text,
            Disabled = disabled,
            Folded = folded,
            Rect = [1, 2, 30, 4],
        };
    }

    [TestCase("#JoinButton", "0.0.0")]
    [TestCase(":Button", "0.0.0 0.0.1")] // A base class counts.
    [TestCase(":Label", "0.0.0.0 0.0.2 0.0.3 0.1")]
    [TestCase("=join", "0.0.0")] // The label inside the button is not a second match.
    [TestCase("~join", "0.0.0 0.0.1")]
    [TestCase("Join", "0.0.0")] // Plain words take an exact text first,
    [TestCase("Late", "0.0.1")] // then a part of one.
    [TestCase("@0.0.3", "0.0.3")]
    [TestCase("@9003", "0.0.3")]
    [TestCase("#Row[1]", "0.0.3")]
    [TestCase("#Row[2]", "")]
    [TestCase("#Row=Second", "0.0.3")]
    [TestCase(":Button#LaterButton", "0.0.1")]
    [TestCase(":OptionsMenu > Second", "0.0.3")]
    [TestCase(":OptionsMenu>:Button[1]", "0.0.1")]
    [TestCase("~\"Speed > 3\"", "0.0.2")]
    [TestCase("Join Later", "0.0.1")]
    [TestCase("Nothing", "")]
    public void SelectorFinds(string selector, string paths)
    {
        var found = UiSelector.Parse(selector).Find(Tree()).Select(n => n.Path);
        Assert.That(string.Join(" ", found), Is.EqualTo(paths));
    }

    [TestCase("")]
    [TestCase(" > :Button")]
    [TestCase(":Button >")]
    [TestCase("#")]
    [TestCase(":Button[x]")]
    [TestCase(":Button[1")]
    [TestCase("=\"open")]
    public void SelectorRefuses(string selector)
    {
        Assert.Throws<HarnessException>(() => UiSelector.Parse(selector));
    }

    [Test]
    public void OneListsWhatItCouldBe()
    {
        var many = Assert.Throws<HarnessException>(() => UiSelector.Parse("#Row").One(Tree()));
        Assert.That(many.Message, Does.Contain("[1] Label #Row \"Second\" @9003"));
        var none = Assert.Throws<HarnessException>(() => UiSelector.Parse("#Gone").One(Tree()));
        Assert.That(none.Message, Does.Contain("no visible control matches #Gone"));
    }

    [Test]
    public void ResultIsOneLine()
    {
        var line = HarnessResult.Done(7, new { nodes = new[] { Node("0.1", "Label", text: "It's\n\"two\" lines") } }).ToLine();
        Assert.That(line, Does.Not.Contain("\n"));

        using var json = JsonDocument.Parse(line);
        Assert.That(json.RootElement.GetProperty("seq").GetInt32(), Is.EqualTo(7));
        Assert.That(json.RootElement.GetProperty("ok").GetBoolean(), Is.True);
        Assert.That(json.RootElement.TryGetProperty("error", out _), Is.False);
        var node = json.RootElement.GetProperty("data").GetProperty("nodes")[0];
        Assert.That(node.EnumerateObject().Select(p => p.Name), Is.EqualTo(new[] { "id", "path", "type", "text", "rect" }));
        Assert.That(node.GetProperty("text").GetString(), Is.EqualTo("It's\n\"two\" lines"));

        Assert.That(HarnessResult.Failed(8, "no").ToLine(), Is.EqualTo("{\"seq\":8,\"ok\":false,\"error\":\"no\"}"));
    }

    [Test]
    public void CommandLineReadsWords()
    {
        var line = new CommandLine("  \"#Search > :LineEdit\"  two  words here ");
        Assert.That(CommandLine.Unquote(line.Need("a selector")), Is.EqualTo("#Search > :LineEdit"));
        Assert.That(line.Rest, Is.EqualTo("two  words here"));

        line = new CommandLine("\"#A > :B\" two");
        Assert.That(line.NeedSelector(), Is.EqualTo("#A > :B"));
        line = new CommandLine("~\"a b\" two");
        Assert.That(line.NeedSelector(), Is.EqualTo("~\"a b\""));

        line = new CommandLine("popup \"no --timeout here\" --timeout 5");
        Assert.That(line.Option("timeout"), Is.EqualTo("5"));
        Assert.That(line.Option("timeout"), Is.Null);
        Assert.That(line.Rest, Is.EqualTo("popup \"no --timeout here\""));

        line = new CommandLine("--all #Row");
        Assert.That(line.Flag("all"), Is.True);
        Assert.That(line.Rest, Is.EqualTo("#Row"));
        Assert.Throws<HarnessException>(() => new CommandLine("1,5").Number("seconds"));
        Assert.That(new CommandLine("1.5").Number("seconds"), Is.EqualTo(1.5f));
        Assert.That(new CommandLine("").Number("seconds", 3), Is.EqualTo(3));
    }

    [TestCase("one", true)]
    [TestCase("burst-2_b", true)]
    [TestCase("", false)]
    [TestCase("../up", false)]
    [TestCase("a b", false)]
    public void NamesStayInTheirFolder(string name, bool valid)
    {
        Assert.That(CommandLine.IsValidName(name), Is.EqualTo(valid));
    }
}
