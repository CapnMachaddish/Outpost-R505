using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using System.Text;
using Content.Shared._WG.BodyRig;
using Robust.Shared.ContentPack;
using Robust.Shared.Utility;

namespace Content.Client._WG.BodyRig;

/// <summary>
/// A content root holding what is baked of custom bodies as RSIs until it is loaded, so sprite layers can draw it like
/// shipped sprites. Clothing maps must load without colour conversion.
/// </summary>
/// <remarks>Mounted once per resource manager, which can't unmount roots; see CustomMarkingResources.</remarks>
public sealed class BodyRigResources : IContentRoot
{
    public static readonly ResPath Prefix = ResPath.Root / "WGBodyRig";

    private static readonly List<WeakReference<BodyRigResources>> Mounted = new();

    private readonly WeakReference<IResourceManager> _owner;

    private readonly MemoryContentRoot _root = new();

    private BodyRigResources(IResourceManager resources)
    {
        _owner = new WeakReference<IResourceManager>(resources);
        resources.AddRoot(Prefix, this);
    }

    public static BodyRigResources For(IResourceManager resources)
    {
        lock (Mounted)
        {
            for (var i = Mounted.Count - 1; i >= 0; i--)
            {
                if (!Mounted[i].TryGetTarget(out var existing) || !existing._owner.TryGetTarget(out var owner))
                {
                    Mounted.RemoveAt(i);
                    continue;
                }

                if (ReferenceEquals(owner, resources))
                    return existing;
            }

            var created = new BodyRigResources(resources);
            Mounted.Add(new WeakReference<BodyRigResources>(created));
            return created;
        }
    }

    void IContentRoot.Mount() => _root.Mount();
    bool IContentRoot.TryGetFile(ResPath path, [NotNullWhen(true)] out Stream? stream) => _root.TryGetFile(path, out stream);
    bool IContentRoot.FileExists(ResPath path) => _root.FileExists(path);
    IEnumerable<ResPath> IContentRoot.FindFiles(ResPath path) => _root.FindFiles(path);
    IEnumerable<string> IContentRoot.GetRelativeFilePaths() => _root.GetRelativeFilePaths();

    public static ResPath PathFor(string name)
    {
        return Prefix / $"{name}.rsi";
    }

    /// <summary>Puts what was drawn out for a body under a name. Only BodyRigSystem.LoadRsi loads it as it is meant.</summary>
    public void Store(string name, byte[] packed)
    {
        _root.AddOrUpdateFile(Packed(name), packed);
    }

    private static ResPath Packed(string name)
    {
        return new ResPath($"{name}.rsic");
    }

    /// <summary>Puts an RSI of one four-facing state with frames under a name. Each frame is a sheet of RGBA bytes of a canvas.</summary>
    /// <param name="delays">How long each frame shows, in seconds.</param>
    public void Store(string name, string state, int canvas, IReadOnlyList<byte[]> frames, IReadOnlyList<float> delays)
    {
        // A state's images go facing by facing, two to a row as in a single frame's sheet.
        var count = frames.Count;
        var row = canvas * 2 * 4;
        var pixels = new byte[row * canvas * 2 * count];
        for (var f = 0; f < BodyRigRules.Facings; f++)
        {
            for (var i = 0; i < count; i++)
            {
                var image = f * count + i;
                for (var y = 0; y < canvas; y++)
                {
                    Array.Copy(frames[i], BodyRigRules.PixelIndex(canvas, f, 0, y),
                        pixels, (image / 2 * canvas + y) * row + image % 2 * canvas * 4, canvas * 4);
                }
            }
        }

        var shows = new StringBuilder();
        for (var i = 0; i < count; i++)
        {
            shows.Append(i > 0 ? "," : "").Append(delays[i].ToString("0.###", CultureInfo.InvariantCulture));
        }

        var rsi = new ResPath($"{name}.rsi");
        _root.AddOrUpdateFile(rsi / $"{state}.png", BodyRigCodec.ToPng(pixels, canvas * 2, canvas * 2 * count));
        _root.AddOrUpdateFile(rsi / "meta.json", Encoding.UTF8.GetBytes(
            $"{{\"version\":1,\"license\":\"CC-BY-SA-3.0\",\"copyright\":\"See the art it is made of\",\"size\":{{\"x\":{canvas},\"y\":{canvas}}},"
            + $"\"states\":[{{\"name\":\"{state}\",\"directions\":4,\"delays\":[[{shows}],[{shows}],[{shows}],[{shows}]]}}]}}"));
    }

    /// <summary>Puts an RSI of four-facing states under a name: each state a sheet of RGBA bytes of a canvas.</summary>
    /// <param name="srgb">False for data, such as displacement maps, that must reach the shader as stored.</param>
    public void Store(string name, int canvas, IReadOnlyList<(string State, byte[] Pixels)> states, bool srgb)
    {
        var rsi = new ResPath($"{name}.rsi");
        foreach (var (state, pixels) in states)
        {
            _root.AddOrUpdateFile(rsi / $"{state}.png", BodyRigCodec.ToPng(pixels, canvas));
        }

        var meta = new StringBuilder();
        meta.Append("{\"version\":1,\"license\":\"CC-BY-SA-3.0\",\"copyright\":\"Made by a player\",\"size\":{\"x\":")
            .Append(canvas).Append(",\"y\":").Append(canvas).Append('}');
        if (!srgb)
            meta.Append(",\"load\":{\"srgb\":false}");

        meta.Append(",\"states\":[");
        for (var i = 0; i < states.Count; i++)
        {
            if (i > 0)
                meta.Append(',');

            meta.Append("{\"name\":\"").Append(states[i].State).Append("\",\"directions\":4}");
        }

        meta.Append("]}");

        // The manifest goes in last: it is what makes the RSI loadable.
        _root.AddOrUpdateFile(rsi / "meta.json", Encoding.UTF8.GetBytes(meta.ToString()));
    }

    /// <summary>Forgets an RSI's files. What was loaded from them stays.</summary>
    public void Remove(string name)
    {
        _root.RemoveFile(Packed(name));
        foreach (var file in new List<ResPath>(_root.FindFiles(new ResPath($"{name}.rsi"))))
        {
            _root.RemoveFile(file);
        }
    }
}
