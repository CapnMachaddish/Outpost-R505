#nullable enable
using System.Collections.Generic;
using Content.Server._WG.CustomItems;
using Content.Shared._WG.CustomItems;
using Content.Shared._WG.Gags;
using Content.Shared._WG.Roles;
using Content.Shared.Preferences.Loadouts;
using NUnit.Framework;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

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

    /// <summary>Text on the items inside comes back out of the same column, apart from the pick's own.</summary>
    [Test]
    public void NestedStorageRoundTrip()
    {
        var stored = WGCustomItemStorage.Add(Colors, new Loadout
        {
            WGCustomName = "The case",
            WGNestedText = new List<WGNestedItemText>
            {
                new() { Item = "Gun", Name = "Old, Faithful", Description = "50% wool, name=x, name.Gun=y & #FF0000" },
                new() { Item = "Odd.Id=1,2", Description = "It's mine." },
            },
        });

        var nested = WGCustomItemStorage.Nested(stored)!;
        Assert.That(nested, Has.Count.EqualTo(2));
        Assert.Multiple(() =>
        {
            Assert.That(WGCustomItemStorage.Name(stored), Is.EqualTo("The case"));
            Assert.That(WGCustomItemStorage.Description(stored), Is.Null, "the gun's description isn't the case's");
            Assert.That(nested[0].Item.Id, Is.EqualTo("Gun"));
            Assert.That(nested[0].Name, Is.EqualTo("Old, Faithful"));
            Assert.That(nested[0].Description, Is.EqualTo("50% wool, name=x, name.Gun=y & #FF0000"));
            Assert.That(nested[1].Item.Id, Is.EqualTo("Odd.Id=1,2"));
            Assert.That(nested[1].Name, Is.Null);
            Assert.That(nested[1].Description, Is.EqualTo("It's mine."));
            Assert.That(WGGagsColors.Parse(stored), Is.EqualTo(WGGagsColors.Parse(Colors)), "the colour reader skips the text");
            Assert.That(WGCustomItemStorage.Nested("#12AB34,name=Old,name.=x,name.Gun"), Is.Null, "a row without any, or a broken one, has none");
        });
    }

    /// <summary>A client's list is cut, cleaned and held to the items the pick really comes with.</summary>
    [Test]
    public void NestedTextIsCleaned()
    {
        var sent = new List<WGNestedItemText>
        {
            null!,
            new() { Item = "Gun", Name = new string('a', 5000) },
            new() { Item = "Gun", Name = "Second" },
            new() { Item = "Crowbar", Name = "Not in there" },
            new() { Item = "Magazine", Name = " ", Description = "[bold]One\nline[/bold]" },
            new() { Item = "Box", Name = " " },
        };
        for (var i = 0; i < 100; i++)
        {
            sent.Add(new WGNestedItemText { Item = "Late", Name = "Late" });
        }

        var clean = WGCustomItemRules.CleanNested(sent, new List<EntProtoId> { "Gun", "Magazine", "Box" })!;
        Assert.That(clean, Has.Count.EqualTo(2));
        Assert.Multiple(() =>
        {
            Assert.That(clean[0].Name, Is.EqualTo(new string('a', WGCustomItemRules.MaxNameLength)));
            Assert.That(clean[1].Name, Is.Null);
            Assert.That(clean[1].Description, Is.EqualTo("One line"));
            Assert.That(WGCustomItemRules.CleanNested(sent, new List<EntProtoId>()), Is.Null);
            Assert.That(WGCustomItemRules.CleanNested(sent, new List<EntProtoId> { "Late" }), Has.Count.EqualTo(1));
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

        var named = role.Clone();
        role.SetWGCustomText("Group", "Item", "The gun", null, "Gun");
        Assert.That(role.Equals(named), Is.False, "text on an item inside is a change to save too");
        Assert.That(named.SelectedLoadouts["Group"][0].WGNestedText, Is.Null, "a copy keeps what it had");

        role.SetWGGagsColors("Group", "Item", new List<Color> { Color.Red });
        Assert.That(role.SelectedLoadouts["Group"][0].WGCustomName, Is.EqualTo("Old Faithful"));
        Assert.That(role.SelectedLoadouts["Group"][0].WGNestedText?[0].Name, Is.EqualTo("The gun"), "nor does a colour take the gun's name");

        role.SetWGCustomText("Group", "Item", " ", null);
        Assert.That(role.SelectedLoadouts["Group"][0].WGNestedText, Has.Count.EqualTo(1), "the gun keeps its name without the case's");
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
