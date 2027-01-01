using System.IO;
using Content.Shared._WG.UploadCache;
using Robust.Client.Audio;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Shared.ContentPack;
using Robust.Shared.Graphics;
using Robust.Shared.Network.Transfer;
using Robust.Shared.Utility;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace Content.Client._WG.UploadCache;

/// <summary>
/// Holds the server's shared files for the life of the client: in memory, and on disk by hash, so a later join (or a later
/// launch) only fetches files it has never had.
/// </summary>
/// <remarks>
/// A client may not add files to the game's own, so nothing finds these through the resource manager: ask here for one's
/// text or picture. A sound is put in the resource cache under its path, where whatever plays it looks.
/// </remarks>
public sealed partial class WGUploadCacheManager
{
    [Dependency] private IResourceCache _resources = default!;
    [Dependency] private IAudioManager _audio = default!;
    [Dependency] private IClyde _clyde = default!;
    [Dependency] private ITransferManager _transfer = default!;
    [Dependency] private ILogManager _logs = default!;

    private static readonly ResPath CacheDir = new("/wolfgate/upload_cache");

    private readonly object _lock = new();

    /// <summary>The files that are here, by path relative to <see cref="WGUploadCache.Root"/>, with their hashes.</summary>
    private readonly Dictionary<ResPath, (string Hash, byte[] Data)> _files = new();

    /// <summary>The sounds that were decoded, with whether they could be, and the pictures that were. Main thread only.</summary>
    private readonly Dictionary<ResPath, (string Hash, bool Works)> _sounds = new();
    private readonly Dictionary<ResPath, (string Hash, Texture? Picture)> _pictures = new();

    /// <summary>Hashes asked for, to the paths waiting on them.</summary>
    private readonly Dictionary<string, List<ResPath>> _pending = new();

    private ISawmill _sawmill = default!;
    private bool _initialized;

    /// <summary>Once per client: entity systems are rebuilt on every connect, and a key can't be added twice.</summary>
    public void Initialize()
    {
        if (_initialized)
            return;

        _initialized = true;
        _sawmill = _logs.GetSawmill("wg.upload_cache");
        _transfer.RegisterTransferMessage(WGUploadCache.TransferKey, OnTransfer);
    }

    /// <summary>The contents of a shared file by its full path, or null while it isn't here.</summary>
    public byte[]? Read(ResPath path) => Find(path)?.Data;

    private (string Hash, byte[] Data)? Find(ResPath path)
    {
        if (!path.TryRelativeTo(WGUploadCache.Root, out var relative))
            return null;

        lock (_lock)
        {
            return _files.TryGetValue(relative.Value, out var file) ? file : null;
        }
    }

    /// <summary>
    /// Has a shared sound in the resource cache under its path. False while the file isn't here, or if it is no sound.
    /// </summary>
    public bool PrepareSound(ResPath path)
    {
        // The engine has files of its own under the same root, uploaded by staff.
        if (Find(path) is not { } file)
            return _resources.ContentFileExists(path);

        if (_sounds.TryGetValue(path, out var known) && known.Hash == file.Hash)
            return known.Works;

        // One that doesn't load isn't tried again until it is replaced.
        _sounds[path] = (file.Hash, false);
        try
        {
            using var stream = new MemoryStream(file.Data, false);
            var sound = file.Data.Length > 0 && file.Data[0] == (byte) 'R'
                ? _audio.LoadAudioWav(stream, path.ToString())
                : _audio.LoadAudioOggVorbis(stream, path.ToString());
            _resources.CacheResource(path, new AudioResource(sound));
        }
        catch (Exception e)
        {
            _sawmill.Error($"The shared sound {path} didn't load: {e.Message}");
            return false;
        }

        _sounds[path] = (file.Hash, true);
        return true;
    }

    /// <summary>A shared picture as a texture. Null while the file isn't here, or if it is no picture.</summary>
    public Texture? GetPicture(ResPath path)
    {
        if (Find(path) is not { } file)
            return _resources.ContentFileExists(path) ? _resources.GetResource<TextureResource>(path).Texture : null;

        if (_pictures.TryGetValue(path, out var known) && known.Hash == file.Hash)
            return known.Picture;

        Texture? picture = null;
        try
        {
            using var image = Image.Load<Rgba32>(new MemoryStream(file.Data, false));
            picture = _clyde.LoadTextureFromImage(image, path.ToString(), TextureLoadParameters.Default);
        }
        catch (Exception e)
        {
            _sawmill.Error($"The shared picture {path} didn't load: {e.Message}");
        }

        _pictures[path] = (file.Hash, picture);
        return picture;
    }

    /// <summary>Takes what the list names from memory or disk, drops what it no longer names, and returns the rest.</summary>
    public List<string> Apply(WGUploadManifestEvent manifest)
    {
        var wanted = new List<string>();
        var listed = new HashSet<ResPath>();
        var hashes = new HashSet<string>();

        lock (_lock)
        {
            // Anything asked for under an older list is asked again if this one still names it.
            _pending.Clear();

            foreach (var entry in manifest.Files)
            {
                if (!WGUploadCache.IsHash(entry.Hash) || entry.Size < 0 || entry.Size > WGUploadCache.MaxFileBytes)
                    continue;

                var path = new ResPath(entry.Path);
                if (path.IsRooted || entry.Path.Contains(".."))
                    continue;

                listed.Add(path);
                hashes.Add(entry.Hash);

                if (_files.TryGetValue(path, out var have) && have.Hash == entry.Hash)
                    continue;

                if (TryReadCached(entry.Hash, entry.Size, out var data))
                {
                    _files[path] = (entry.Hash, data);
                    continue;
                }

                if (!_pending.TryGetValue(entry.Hash, out var waiting))
                {
                    _pending[entry.Hash] = waiting = new List<ResPath>();
                    wanted.Add(entry.Hash);
                }

                if (!waiting.Contains(path))
                    waiting.Add(path);
            }

            foreach (var path in new List<ResPath>(_files.Keys))
            {
                if (!listed.Contains(path))
                    _files.Remove(path);
            }
        }

        PruneDisk(hashes);
        return wanted;
    }


    private bool TryReadCached(string hash, int size, out byte[] data)
    {
        data = Array.Empty<byte>();
        var file = CacheDir / hash;
        try
        {
            if (!_resources.UserData.Exists(file))
                return false;

            using (var stream = _resources.UserData.OpenRead(file))
            using (var copy = new MemoryStream())
            {
                stream.CopyTo(copy);
                data = copy.ToArray();
            }

            if (data.Length == size && WGUploadCache.Hash(data) == hash)
                return true;

            _resources.UserData.Delete(file);
        }
        catch (Exception e)
        {
            _sawmill.Warning($"Could not read cached file {hash}: {e.Message}");
        }

        return false;
    }

    private void WriteCached(string hash, byte[] data)
    {
        try
        {
            _resources.UserData.CreateDir(CacheDir);
            using var file = _resources.UserData.OpenWrite(CacheDir / hash);
            file.Write(data);
        }
        catch (Exception e)
        {
            _sawmill.Warning($"Could not cache file {hash}; it will be fetched again next time: {e.Message}");
        }
    }

    /// <summary>Deletes cached files the server no longer lists, so the cache stays the size of what it shares.</summary>
    private void PruneDisk(HashSet<string> keep)
    {
        try
        {
            if (!_resources.UserData.IsDir(CacheDir))
                return;

            foreach (var name in new List<string>(_resources.UserData.DirectoryEntries(CacheDir)))
            {
                if (!keep.Contains(name))
                    _resources.UserData.Delete(CacheDir / name);
            }
        }
        catch (Exception e)
        {
            _sawmill.Warning($"Could not tidy the file cache: {e.Message}");
        }
    }

    private async void OnTransfer(TransferReceivedEvent transfer)
    {
        try
        {
            await using var stream = transfer.DataStream;
            await WGUploadCache.ReadFiles(stream, Receive);
        }
        catch (Exception e)
        {
            _sawmill.Error($"Error while receiving shared files: {e}");
        }
    }

    /// <summary>Keeps a file that arrived, if it is one this client asked for and its hash checks out.</summary>
    public void Receive(string hash, byte[] data)
    {
        if (!WGUploadCache.IsHash(hash) || WGUploadCache.Hash(data) != hash)
        {
            _sawmill.Warning($"Shared file {hash} arrived with the wrong contents; ignored.");
            return;
        }

        lock (_lock)
        {
            if (!_pending.Remove(hash, out var paths))
                return;

            foreach (var path in paths)
            {
                _files[path] = (hash, data);
            }
        }

        WriteCached(hash, data);
    }
}
