using System.IO;
using System.IO.Compression;
using System.Text;
using System.Threading.Channels;
using System.Threading.Tasks;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.Serialization.Markdown;
using Robust.Shared.Serialization.Markdown.Mapping;
using Robust.Shared.Serialization.Markdown.Sequence;
using Robust.Shared.Serialization.Markdown.Value;
using YamlDotNet.Core;
using YamlDotNet.Core.Events;

namespace Content.Server._WG.Shards;

/// <summary>
/// Writes a zone's file: an ordinary map file, compressed, with its things in the order they were handed over. Each
/// slice becomes text on another thread at once. A save that kept the whole zone in memory until the end would leave all
/// of it to be moved whenever memory is cleaned up, which stopped the server for up to 180 ms.
/// </summary>
/// <remarks>The last thing in a file is a mark, without which it isn't read. A file that was cut short doesn't have it.</remarks>
public sealed class WGShardWriter : IDisposable
{
    /// <summary>Goes up when older files need a step of their own to be read.</summary>
    public const int Version = 1;

    /// <summary>The part of the file that is this module's own.</summary>
    public const string Own = "wgShard";

    private const string End = "end";
    private const string Whole = "whole";

    /// <summary>Bytes of text compressed at a time. In smaller pieces the file gets three times as large.</summary>
    private const int PieceSize = 64 * 1024;

    private readonly Channel<SequenceDataNode> _slices = Channel.CreateUnbounded<SequenceDataNode>(
        new UnboundedChannelOptions { SingleReader = true, SingleWriter = true });

    private MappingDataNode? _end;

    /// <summary>Done when the file is on disk and has been read back. Holds its size in bytes.</summary>
    public readonly Task<int> Written;

    /// <param name="file">Open for reading and writing, and closed by the writer.</param>
    public WGShardWriter(Stream file)
    {
        Written = Task.Run(() => Write(file));
    }

    /// <summary>Hands over some of the zone's things, grouped by prototype. They may not be touched afterwards.</summary>
    public void Add(SequenceDataNode groups)
    {
        _slices.Writer.TryWrite(groups);
    }

    /// <summary>Hands over everything in the file beside the things, after the last of them.</summary>
    /// <param name="own">This module's own part.</param>
    public void Finish(MappingDataNode end, MappingDataNode own)
    {
        own["version"] = new ValueDataNode($"{Version}");
        own[End] = new ValueDataNode(Whole);
        end[Own] = own;
        _end = end;
        _slices.Writer.Complete();
    }

    /// <summary>Gives the file up if it isn't finished.</summary>
    public void Dispose()
    {
        _slices.Writer.TryComplete(new OperationCanceledException());
    }

    private async Task<int> Write(Stream file)
    {
        await using var disk = file;
        using var packed = new MemoryStream();
        await using (var brotli = new BrotliStream(packed, CompressionLevel.Optimal, leaveOpen: true))
        await using (var pieces = new BufferedStream(brotli, PieceSize))
        await using (var text = new StreamWriter(pieces, new UTF8Encoding(false)))
        {
            var yaml = new Emitter(text);
            yaml.Emit(new StreamStart());
            yaml.Emit(new DocumentStart());
            yaml.Emit(new MappingStart(AnchorName.Empty, TagName.Empty, false, MappingStyle.Block));
            Emit(yaml, new ValueDataNode("entities"));
            yaml.Emit(new SequenceStart(AnchorName.Empty, TagName.Empty, true, SequenceStyle.Block));
            await foreach (var groups in _slices.Reader.ReadAllAsync())
            {
                foreach (var group in groups)
                {
                    Emit(yaml, group);
                }
            }

            yaml.Emit(new SequenceEnd());
            foreach (var (key, value) in _end!)
            {
                Emit(yaml, new ValueDataNode(key));
                Emit(yaml, value);
            }

            yaml.Emit(new MappingEnd());
            yaml.Emit(new DocumentEnd(true));
            yaml.Emit(new StreamEnd());
        }

        var bytes = packed.ToArray();
        await disk.WriteAsync(bytes);
        if (disk is FileStream real)
            real.Flush(flushToDisk: true);

        disk.Position = 0;
        var back = new byte[bytes.Length];
        await disk.ReadExactlyAsync(back);
        if (!back.AsSpan().SequenceEqual(bytes))
            throw new IOException("The file on disk isn't what was written.");

        return bytes.Length;
    }

    /// <summary>Writes a node the way the engine's own files are written, without making a second tree of it first.</summary>
    private static void Emit(Emitter yaml, DataNode node)
    {
        var tag = string.IsNullOrEmpty(node.Tag) ? TagName.Empty : new TagName(node.Tag);
        switch (node)
        {
            case ValueDataNode value:
                var text = value.IsNull ? "null" : value.Value;
                var quote = !value.IsNull && (ValueDataNode.IsNullLiteral(text) || string.IsNullOrWhiteSpace(text));
                yaml.Emit(new Scalar(AnchorName.Empty, tag, text, quote ? ScalarStyle.DoubleQuoted : ScalarStyle.Any, tag.IsEmpty, tag.IsEmpty));
                break;
            case SequenceDataNode sequence:
                yaml.Emit(new SequenceStart(AnchorName.Empty, tag, tag.IsEmpty, SequenceStyle.Any));
                foreach (var child in sequence)
                {
                    Emit(yaml, child);
                }

                yaml.Emit(new SequenceEnd());
                break;
            case MappingDataNode mapping:
                // Never implicit: YamlDotNet would leave the tag out.
                yaml.Emit(new MappingStart(AnchorName.Empty, tag, false, MappingStyle.Any));
                foreach (var (key, child) in mapping)
                {
                    Emit(yaml, mapping.GetKeyNode(key));
                    Emit(yaml, child);
                }

                yaml.Emit(new MappingEnd());
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(node));
        }
    }

    /// <summary>Reads a zone's file into what the map loader takes. Touches no game state, so it may run on any thread.</summary>
    /// <param name="file">Closed afterwards.</param>
    public static MappingDataNode Read(Stream file)
    {
        using var disk = file;
        using var brotli = new BrotliStream(disk, CompressionMode.Decompress);
        using var text = new StreamReader(brotli, Encoding.UTF8);
        if (!MapLoaderSystem.TryParse(text, out var data)
            || !data.TryGet<MappingDataNode>(Own, out var own)
            || !own.TryGet<ValueDataNode>(End, out var end)
            || end.Value != Whole)
        {
            throw new InvalidDataException("The file was cut short or isn't a zone.");
        }

        var version = own.Get<ValueDataNode>("version").AsInt();
        if (version > Version)
            throw new InvalidDataException($"The file is of version {version}, and this server reads up to {Version}.");

        data.Remove(Own);
        return data;
    }
}
