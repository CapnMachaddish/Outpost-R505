using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Content.Shared._WG.GameHub;
using Robust.Shared.Asynchronous;
using Robust.Shared.ContentPack;
using Robust.Shared.Network;
using Robust.Shared.Network.Transfer;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client._WG.GameHub;

public enum WGGameDataStatus : byte
{
    Unknown,
    Missing,
    Downloading,
    Ready,
    Failed,
}

/// <summary>Receives game data from the server and keeps it in the player's user data between sessions.</summary>
public sealed partial class WGGameDataManager
{
    private static readonly ResPath Folder = new("/wolfgate_games");

    [Dependency] private ILogManager _log = default!;
    [Dependency] private IClientNetManager _net = default!;
    [Dependency] private IPrototypeManager _protos = default!;
    [Dependency] private IResourceManager _resources = default!;
    [Dependency] private ITaskManager _task = default!;
    [Dependency] private ITransferManager _transfer = default!;

    private readonly Dictionary<string, Entry> _entries = new();
    private ISawmill _sawmill = default!;

    public void Initialize()
    {
        _sawmill = _log.GetSawmill("gamehub");
        _transfer.RegisterTransferMessage(WGGameHubProtocol.TransferKey, OnTransfer);
        _net.RegisterNetMessage<MsgWGGameData>(OnMessage);
    }

    /// <summary>Asks the server what the current data for a game is.</summary>
    public void RequestManifest(string game)
    {
        if (!NeedsData(game))
            return;

        _net.ClientSendMessage(new MsgWGGameData { Kind = WGGameDataMessage.ManifestRequest, Game = game });
    }

    /// <summary>Asks the server to stream a game's data.</summary>
    public void RequestDownload(string game)
    {
        BeginDownload(game);
        _net.ClientSendMessage(new MsgWGGameData { Kind = WGGameDataMessage.DownloadRequest, Game = game });
    }

    private void OnMessage(MsgWGGameData message)
    {
        switch (message.Kind)
        {
            case WGGameDataMessage.Manifest:
                SetManifest(message.Game, message.Size, message.Version);
                break;
            case WGGameDataMessage.DownloadFailed:
                SetFailed(message.Game);
                break;
        }
    }

    public WGGameDataStatus GetStatus(string game) => NeedsData(game) ? GetEntry(game).Status : WGGameDataStatus.Ready;

    /// <summary>Whether a game has anything to download.</summary>
    private bool NeedsData(string game) => !_protos.TryIndex<WGGamePrototype>(game, out var proto) || proto.DataPath != null;

    public (long Received, long Total) GetProgress(string game)
    {
        var entry = GetEntry(game);
        return (Interlocked.Read(ref entry.Received), entry.Total);
    }

    /// <summary>The server said what the current data is; decides whether this client has it.</summary>
    public void SetManifest(string game, long size, string version)
    {
        var entry = GetEntry(game);
        entry.Total = size;
        entry.Version = version;

        if (entry.Status == WGGameDataStatus.Downloading)
            return;

        entry.Status = HasVersion(game, size, version) ? WGGameDataStatus.Ready : WGGameDataStatus.Missing;
    }

    public void BeginDownload(string game)
    {
        _resources.UserData.CreateDir(Folder);

        var entry = GetEntry(game);
        entry.Status = WGGameDataStatus.Downloading;
        Interlocked.Exchange(ref entry.Received, 0);
    }

    public void SetFailed(string game)
    {
        GetEntry(game).Status = WGGameDataStatus.Failed;
    }

    /// <summary>Opens a downloaded game's data. Only call when its status is Ready.</summary>
    public Stream OpenData(string game)
    {
        return _resources.UserData.OpenRead(DataPath(game));
    }

    private Entry GetEntry(string game)
    {
        lock (_entries)
        {
            if (!_entries.TryGetValue(game, out var entry))
                _entries[game] = entry = new Entry();

            return entry;
        }
    }

    private ResPath DataPath(string game)
    {
        // The engine only lets a client save certain file types.
        return Folder / string.Concat(_protos.Index<WGGamePrototype>(game).DataFile, ".dat");
    }

    private bool HasVersion(string game, long size, string version)
    {
        var data = _resources.UserData;
        var path = DataPath(game);
        MoveOldDownload(game, path);
        if (!data.Exists(path) || !data.TryReadAllText(VersionPath(path), out var stored))
            return false;

        using var file = data.OpenRead(path);
        return file.Length == size && stored == version;
    }

    /// <summary>Keeps a download saved under the name used before the engine limited file types.</summary>
    private void MoveOldDownload(string game, ResPath path)
    {
        var data = _resources.UserData;
        var old = Folder / _protos.Index<WGGamePrototype>(game).DataFile;
        var oldVersion = old.WithName(string.Concat(old.Filename, ".version"));
        if (data.Exists(path) || !data.Exists(old) || !data.TryReadAllText(oldVersion, out var version))
            return;

        // The version goes first, so a move cut short is picked up again next time.
        data.WriteAllText(VersionPath(path), version);
        data.Rename(old, path);
        data.Delete(oldVersion);
    }

    private static ResPath VersionPath(ResPath data) => data.WithName(string.Concat(data.Filename, ".txt"));

    private async void OnTransfer(TransferReceivedEvent ev)
    {
        await Receive(ev.DataStream);
    }

    /// <summary>Reads one game data stream through to the player's game folder.</summary>
    public async Task Receive(Stream source)
    {
        string? game = null;
        try
        {
            await using var stream = source;

            var lengthBytes = new byte[4];
            await stream.ReadExactlyAsync(lengthBytes);
            var headerLength = BitConverter.ToInt32(lengthBytes, 0);
            if (headerLength is <= 0 or > WGGameHubProtocol.MaxHeaderBytes)
                throw new IOException("Bad game data header.");

            var headerBytes = new byte[headerLength];
            await stream.ReadExactlyAsync(headerBytes);

            using var reader = new BinaryReader(new MemoryStream(headerBytes));
            game = reader.ReadString();
            var size = reader.ReadInt64();
            var version = reader.ReadString();

            var entry = GetEntry(game);
            var target = DataPath(game);
            entry.Total = size;

            var part = target.WithName(string.Concat(target.Filename, ".tmp"));
            await using (var file = _resources.UserData.OpenWrite(part))
            {
                var chunk = new byte[81920];
                long received = 0;
                int read;
                while ((read = await stream.ReadAsync(chunk)) > 0)
                {
                    received += read;
                    if (received > size)
                        throw new IOException("Game data is larger than the server said.");

                    await file.WriteAsync(chunk.AsMemory(0, read));
                    Interlocked.Exchange(ref entry.Received, received);
                }

                if (received != size)
                    throw new IOException("Game data ended early.");
            }

            var finished = game;
            _task.RunOnMainThread(() => Finish(finished, part, target, version, size));
        }
        catch (Exception e)
        {
            var failed = game;
            _task.RunOnMainThread(() =>
            {
                _sawmill.Warning($"Game data download failed: {e.Message}");
                if (failed != null)
                    SetFailed(failed);
            });
        }
    }

    private void Finish(string game, ResPath part, ResPath target, string version, long size)
    {
        var data = _resources.UserData;
        if (data.Exists(target))
            data.Delete(target);

        data.Rename(part, target);
        data.WriteAllText(VersionPath(target), version);
        SetManifest(game, size, version);
        GetEntry(game).Status = WGGameDataStatus.Ready;
    }

    private sealed class Entry
    {
        public WGGameDataStatus Status;
        public long Received;
        public long Total;
        public string? Version;
    }
}
