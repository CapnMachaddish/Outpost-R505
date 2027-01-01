using System.Collections.Generic;
using System.IO;
using Content.Shared._WG.BodyRig;
using NUnit.Framework;

namespace Content.Tests._WG.BodyRig;

/// <summary>Tests aren't sandboxed, so they read pixels by index, as the server does.</summary>
public static class BodyRigTestPixels
{
    public static readonly BodyRigCodec.PixelReader Read = Content.Server._WG.BodyRig.BodyRigPixels.Read;

    /// <summary>The shipped human sprites.</summary>
    public static List<byte[]> HumanSheets()
    {
        var dir = TestContext.CurrentContext.TestDirectory;
        while (dir != null && !Directory.Exists(Path.Combine(dir, "Resources")))
            dir = Path.GetDirectoryName(dir);
        Assert.That(dir, Is.Not.Null);

        var sheets = new List<byte[]>();
        foreach (var state in BodyRigHuman.States)
        {
            var png = File.ReadAllBytes(Path.Combine(dir!, "Resources", "Textures", BodyRigHuman.Rsi, $"{state}.png"));
            var sheet = BodyRigCodec.FromPng(png, BodyRigRules.FrameSize, Read);
            Assert.That(sheet, Is.Not.Null, state);
            sheets.Add(sheet!);
        }

        return sheets;
    }
}
