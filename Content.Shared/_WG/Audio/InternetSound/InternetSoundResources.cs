using System.Buffers.Binary;
using System.Text;

using Robust.Shared.ContentPack;
using Robust.Shared.Utility;

namespace Content.Shared._WG.Audio.InternetSound;

/// <summary>
/// Active internet sounds on the server and clients. Each downloaded track has a resource path of its own, usable by
/// positional PA playback and by replay recordings: the server mounts <see cref="Files"/>, and a client, which may not add
/// files to the game's, puts the decoded sound in its resource cache (<see cref="Stored"/>).
/// </summary>
/// <remarks>
/// There is one per resource manager. Entity systems are rebuilt on reconnect; this outlives them.
/// </remarks>
public sealed class InternetSoundResources
{
    /// <summary>
    /// What the paths of the tracks start with. Nothing ships under this path, so it can't shadow a real resource.
    /// </summary>
    public static readonly ResPath Prefix = ResPath.Root / "WGInternetSound";

    private static readonly List<InternetSoundResources> Known = new();

    private readonly WeakReference<IResourceManager> _owner;

    private readonly MemoryContentRoot _root = new();

    /// <summary>The tracks as files, for the server to mount under <see cref="Prefix"/>.</summary>
    public MemoryContentRoot Files => _root;

    private InternetSoundResources(IResourceManager resources)
    {
        _owner = new WeakReference<IResourceManager>(resources);
    }

    /// <summary>
    /// The tracks of the server or client with this resource manager.
    /// </summary>
    public static InternetSoundResources For(IResourceManager resources)
    {
        lock (Known)
        {
            for (var i = Known.Count - 1; i >= 0; i--)
            {
                var existing = Known[i];
                if (!existing._owner.TryGetTarget(out var owner))
                {
                    Known.RemoveAt(i);
                    continue;
                }

                if (ReferenceEquals(owner, resources))
                    return existing;
            }

            var created = new InternetSoundResources(resources);
            Known.Add(created);
            return created;
        }
    }

    /// <summary>
    /// Whether there is a sound under a path: a track that is here, or a file of the game's.
    /// </summary>
    public static bool Exists(IResourceManager resources, ResPath path)
    {
        return path.Directory == Prefix
            ? int.TryParse(path.FilenameWithoutExtension, out var id) && For(resources).Has(id)
            : resources.ContentFileExists(path);
    }

    /// <summary>
    /// Full path of the sound with this id. Ids are never reused, because the server caches audio length
    /// by filename forever and would hand a later track the wrong duration.
    /// </summary>
    public static string PathFor(int id)
    {
        return (Prefix / $"{id}.ogg").ToString();
    }

    private static ResPath RelativeFor(int id)
    {
        return new ResPath($"{id}.ogg");
    }

    /// <summary>Raised with a track's bytes when it is stored.</summary>
    public event Action<int, byte[]>? Stored;

    public IEnumerable<InternetSoundReplayAsset> ReplayAssets()
    {
        foreach (var (path, bytes) in _root.GetAllFiles())
        {
            if (int.TryParse(path.FilenameWithoutExtension, out var id))
                yield return new InternetSoundReplayAsset(id, bytes);
        }
    }

    public void Store(int id, byte[] audio)
    {
        _root.AddOrUpdateFile(RelativeFor(id), audio);
        Stored?.Invoke(id, audio);
    }

    public bool Has(int id)
    {
        return _root.FileExists(RelativeFor(id));
    }

    public void Remove(int id)
    {
        _root.RemoveFile(RelativeFor(id));
    }


    public IEnumerable<int> StoredIds()
    {
        foreach (var path in _root.GetAllFiles())
        {
            if (int.TryParse(path.relPath.FilenameWithoutExtension, out var id))
                yield return id;
        }
    }

    public void Clear()
    {
        _root.Clear();
    }

    /// <summary>
    /// A few samples of 8 kHz mono silence as a PCM wav, under a hundred bytes. The client puts it in the place of a track
    /// it is done with.
    /// </summary>
    public static readonly byte[] SilentWav = BuildSilentWav();

    private static byte[] BuildSilentWav()
    {
        const int sampleRate = 8000;
        const int samples = 16;
        const int dataBytes = samples * sizeof(short);

        var wav = new byte[44 + dataBytes];
        var span = wav.AsSpan();

        Encoding.ASCII.GetBytes("RIFF", span[..4]);
        BinaryPrimitives.WriteInt32LittleEndian(span[4..], 36 + dataBytes);
        Encoding.ASCII.GetBytes("WAVE", span[8..12]);

        Encoding.ASCII.GetBytes("fmt ", span[12..16]);
        BinaryPrimitives.WriteInt32LittleEndian(span[16..], 16); // Chunk size.
        BinaryPrimitives.WriteInt16LittleEndian(span[20..], 1); // PCM.
        BinaryPrimitives.WriteInt16LittleEndian(span[22..], 1); // Mono.
        BinaryPrimitives.WriteInt32LittleEndian(span[24..], sampleRate);
        BinaryPrimitives.WriteInt32LittleEndian(span[28..], sampleRate * sizeof(short)); // Byte rate.
        BinaryPrimitives.WriteInt16LittleEndian(span[32..], sizeof(short)); // Block align.
        BinaryPrimitives.WriteInt16LittleEndian(span[34..], 16); // Bits per sample.

        Encoding.ASCII.GetBytes("data", span[36..40]);
        BinaryPrimitives.WriteInt32LittleEndian(span[40..], dataBytes);

        // The samples themselves are already zero, which is silence.
        return wav;
    }
}
