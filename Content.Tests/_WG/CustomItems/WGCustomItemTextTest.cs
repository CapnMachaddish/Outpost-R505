#nullable enable
using System.Collections.Generic;
using Content.Server._WG.CustomItems;
using Content.Shared._WG.CustomItems;
using Content.Shared._WG.Gags;
using Content.Shared._WG.Roles;
using Content.Shared.Preferences.Loadouts;
using NUnit.Framework;
using Robust.Shared.Maths;

namespace Content.Tests._WG.CustomItems;

/// <summary>Cleaning of the text players write on items, and how it is kept beside the colours.</summary>
[TestFixture]
[TestOf(typeof(WGCustomItemRules))]
[TestOf(typeof(WGCustomItemStorage))]
public sealed class WGCustomItemTextTest
{
    private const string Colors = "#12AB34,#FF0000";

    [TestCase(null, null)]
    [TestCase("", null)]
    [TestCase("  \n\t ", null)]
    [TestCase("Old Faithful", "Old Faithful")]
    [TestCase("  Old   Faithful ", "Old Faithful")]
    [TestCase("Old\r\nFaithful\u2028II", "Old Faithful II")]
    [TestCase("[color=red]Old[/color] [bold]Faithful[/bold]", "Old Faithful")]
    [TestCase("\\[bold]Old", "boldOld")]
    [TestCase("O\u200Bl\u202Ed\u0301", "Old")]
    [TestCase("\u3164\u115F\u1160\uFFA0\u2800\uFFFC", null)]
    [TestCase("O\u3164ld", "Old")]
    [TestCase("Żółć, 50% & \"x\"", "Żółć, 50% & \"x\"")]
    public void CleansText(string? sent, string? kept)
    {
        var clean = WGCustomItemRules.Clean(sent, WGCustomItemRules.MaxNameLength);
        Assert.That(clean, Is.EqualTo(kept));
        Assert.That(WGCustomItemRules.Clean(clean, WGCustomItemRules.MaxNameLength), Is.EqualTo(clean), "clean text stays as it is");
    }

    [Test]
    public void CutsLongText()
    {
        var name = WGCustomItemRules.Clean(new string('a', 100_000), WGCustomItemRules.MaxNameLength);
        Assert.That(name, Has.Length.EqualTo(WGCustomItemRules.MaxNameLength));
    }

    /// <summary>The colours, the name and the description come back out of one column, whatever signs they hold.</summary>
    [TestCase("", "Old, Faithful", "50% wool, name=x, description=y & #FF0000")]
    [TestCase(Colors, "Old, Faithful", "It's mine.")]
    [TestCase(Colors, "Old Faithful", null)]
    [TestCase(Colors, null, "It's mine.")]
    [TestCase("", null, null)]
    public void StorageRoundTrip(string colors, string? name, string? description)
    {
        var stored = WGCustomItemStorage.Add(colors, new Loadout { WGCustomName = name, WGCustomDescription = description });

        Assert.Multiple(() =>
        {
            Assert.That(WGCustomItemStorage.Name(stored), Is.EqualTo(name));
            Assert.That(WGCustomItemStorage.Description(stored), Is.EqualTo(description));
            Assert.That(WGGagsColors.Parse(stored), Is.EqualTo(WGGagsColors.Parse(colors)),
                "the colour reader, all an older build has, skips the text");
        });
    }

    /// <summary>A row saved before names existed has none, and one without text is saved as it always was.</summary>
    [Test]
    public void OldRowsAreUnchanged()
    {
        Assert.Multiple(() =>
        {
            Assert.That(WGCustomItemStorage.Name(Colors), Is.Null);
            Assert.That(WGCustomItemStorage.Description(string.Empty), Is.Null);
            Assert.That(WGCustomItemStorage.Add(Colors, new Loadout()), Is.EqualTo(Colors));
            Assert.That(WGCustomItemStorage.Add(string.Empty, new Loadout()), Is.Empty);
        });
    }

    /// <summary>Recolouring an item keeps its text, and new text keeps its colours.</summary>
    [Test]
    public void TextAndColoursKeepEachOther()
    {
        var role = new RoleLoadout("Role");
        role.SelectedLoadouts["Group"] = new List<Loadout> { new() { Prototype = "Item" } };
        var before = role.Clone();

        role.SetWGCustomText("Group", "Item", "Old Faithful", "It's mine.");
        Assert.That(role.Equals(before), Is.False, "new text is a change to save");

        role.SetWGGagsColors("Group", "Item", new List<Color> { Color.Red });
        Assert.That(role.SelectedLoadouts["Group"][0].WGCustomName, Is.EqualTo("Old Faithful"));

        role.SetWGCustomText("Group", "Item", " ", null);
        var item = role.SelectedLoadouts["Group"][0];
        Assert.Multiple(() =>
        {
            Assert.That(item.WGGagsColors, Has.Count.EqualTo(1));
            Assert.That(item.WGCustomName, Is.Null, "an emptied field clears the name");
            Assert.That(item.WGCustomDescription, Is.Null);
        });
    }

    [TestCase("my Adm1n coat", true)]
    [TestCase("A D M I N", true)]
    [TestCase("badminton racket", false)]
    public void BlockedWordsMatchWhole(string text, bool blocked)
    {
        Assert.That(CustomJobTitleRules.ContainsAny(text, new[] { "admin", " rude phrase" }), Is.EqualTo(blocked));
    }
}
