using System;
using System.Collections.Generic;
using System.IO;
using Content.Client.Harness.Protocol;
using Robust.Shared.ContentPack;
using Robust.Shared.IoC;
using Robust.Shared.Log;
using Robust.Shared.Utility;

namespace Content.Client.Harness;

/// <summary>
/// Reads command files from harness/name/inbox in the user data folder, one at a time and in the order of their
/// numbers, and writes one line of JSON for each to harness/name/outbox.
/// </summary>
public sealed partial class HarnessHost
{
    [Dependency] private IResourceManager _resources = default!;

    private readonly ISawmill _log = Logger.GetSawmill("harness");
    private readonly ResPath _folder;
    private readonly ResPath _inbox;
    private readonly ResPath _outbox;
    private readonly HarnessCommands _commands;

    private int _seq;
    private int _last;
    private IEnumerator<object?>? _running;

    public HarnessHost(string name)
    {
        IoCManager.InjectDependencies(this);

        _folder = new ResPath("/harness") / name;
        _inbox = _folder / "inbox";
        _outbox = _folder / "outbox";
        foreach (var dir in new[] { _inbox, _outbox, _folder / "shots" })
        {
            _resources.UserData.CreateDir(dir);
        }

        _commands = new HarnessCommands(_folder);
        Write("ready.json", HarnessResult.Done(0, new { name, pid = Environment.ProcessId }).ToLine());
        _log.Info($"Harness '{name}' is listening.");
    }

    public void Update()
    {
        try
        {
            _commands.FrameUpdate();
        }
        catch (Exception e)
        {
            _log.Error($"Harness frame update failed: {e}");
        }

        if (_running == null && ReadNext() is { } line)
        {
            _log.Debug($"{_seq}: {line}");
            Step(() => _running = _commands.Run(line));
        }

        if (_running != null)
            Step(Advance);
    }

    // Whatever goes wrong in a command is its answer, and never the client's end.
    private void Step(Action step)
    {
        try
        {
            step();
        }
        catch (HarnessException e)
        {
            Finish(HarnessResult.Failed(_seq, e.Message));
        }
        catch (Exception e)
        {
            _log.Error($"Command {_seq} failed: {e}");
            Finish(HarnessResult.Failed(_seq, $"{e.GetType().Name}: {e.Message}"));
        }
    }

    private void Advance()
    {
        if (!_running!.MoveNext())
            Finish(HarnessResult.Done(_seq, null));
        else if (_running.Current is { } data)
            Finish(HarnessResult.Done(_seq, data));
    }

    /// <summary>Takes the next command file, if there is one.</summary>
    private string? ReadNext()
    {
        var next = int.MaxValue;
        foreach (var file in _resources.UserData.DirectoryEntries(_inbox))
        {
            if (file.EndsWith(".cmd") && int.TryParse(file.AsSpan(0, file.Length - 4), out var seq) && seq > _last)
                next = Math.Min(next, seq);
        }

        if (next == int.MaxValue)
            return null;

        string line;
        try
        {
            using var stream = _resources.UserData.Open(_inbox / $"{next}.cmd", FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream);
            line = reader.ReadToEnd();
        }
        catch (IOException)
        {
            // Another program, such as a virus scanner, has the file for a moment.
            return null;
        }

        _seq = _last = next;
        return line;
    }

    private void Finish(HarnessResult result)
    {
        _running?.Dispose();
        _running = null;
        _commands.Release();
        Write($"{result.Seq}.json", result.ToLine());
        _resources.UserData.Delete(_inbox / $"{result.Seq}.cmd");
    }

    // The reader never sees half a file: it gets its name once it is whole.
    private void Write(string name, string line)
    {
        var temp = _outbox / $"{name}.tmp";
        _resources.UserData.WriteAllText(temp, line + "\n");
        _resources.UserData.Delete(_outbox / name);
        _resources.UserData.Rename(temp, _outbox / name);
    }

    public void Shutdown()
    {
        if (_running != null)
            Finish(_commands.Quitting ? HarnessResult.Done(_seq, "quit") : HarnessResult.Failed(_seq, "the client closed"));

        _resources.UserData.Delete(_outbox / "ready.json");
    }
}
