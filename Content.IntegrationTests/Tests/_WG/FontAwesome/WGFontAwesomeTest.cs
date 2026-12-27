using System.Linq;
using Content.Client._WG.FontAwesome;
using Robust.Client.UserInterface.RichText;
using Robust.Shared.ContentPack;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.FontAwesome;

/// <summary>The shared Font Awesome set: its name map, fonts and rendered textures agree.</summary>
[TestFixture]
[TestOf(typeof(WGFontAwesome))]
public sealed class WGFontAwesomeTest
{
    [Test]
    public async Task NamesFontsAndTexturesAgree()
    {
        await using var pair = await PoolManager.GetServerClient();

        await pair.Client.WaitAssertion(() =>
        {
            var protos = pair.Client.ResolveDependency<IPrototypeManager>();
            var res = pair.Client.ResolveDependency<IResourceManager>();

            foreach (var font in new[] { WGFontAwesome.SolidFont, WGFontAwesome.RegularFont, WGFontAwesome.BrandsFont })
            {
                Assert.That(protos.HasIndex<FontPrototype>(font), Is.True, $"no font prototype {font}");
            }

            Assert.Multiple(() =>
            {
                Assert.That(WGFontAwesome.TryGetGlyph("house", out var house), Is.True);
                Assert.That(house, Is.EqualTo(""));
                Assert.That(WGFontAwesome.TryGetGlyph("home", out var home), Is.True, "aliases should resolve");
                Assert.That(home, Is.EqualTo(house));
                Assert.That(WGFontAwesome.TryGetGlyph("no-such-icon", out _), Is.False);
                Assert.That(WGFontAwesome.HasStyle("github", WGFontAwesomeStyle.Brands), Is.True);
                Assert.That(WGFontAwesome.HasStyle("square-check", WGFontAwesomeStyle.Regular), Is.True);

                var label = WGFontAwesome.Label("github", style: WGFontAwesomeStyle.Solid);
                Assert.That(label.Text, Is.Not.Empty, "a brand icon asked for in solid should fall back to brands");
                Assert.That(label.FontOverride, Is.Not.Null);
            });

            // Every rendered texture is a real icon of its folder's style, so a typo in the render list shows up here.
            foreach (var style in Enum.GetValues<WGFontAwesomeStyle>())
            {
                var folder = new ResPath($"/Textures/_WG/FontAwesome/{style}");
                var names = res.ContentFindFiles(folder)
                    .Select(p => p.Filename)
                    .Where(f => f.EndsWith(".svg.192dpi.png"))
                    .Select(f => f[..^".svg.192dpi.png".Length])
                    .ToList();

                foreach (var name in names)
                {
                    Assert.That(WGFontAwesome.HasStyle(name, style), Is.True, $"{folder}/{name} is not a {style} icon");
                }
            }
        });

        await pair.CleanReturnAsync();
    }
}
