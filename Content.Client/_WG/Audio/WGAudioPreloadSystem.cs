using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Robust.Client.Audio;
using Robust.Client.ResourceManagement;
using Robust.Shared.Utility;

namespace Content.Client._WG.Audio;

/// <summary>Decodes long audio off the main thread before it plays, to be cached for good or lent out and freed.</summary>
public sealed partial class WGAudioPreloadSystem : EntitySystem
{
    [Dependency] private IAudioManager _audio = default!;
    [Dependency] private IResourceCache _cache = default!;

    /// <summary>A decode under way. The worker sets the result before it marks the stream done, and only then is it read.</summary>
    private sealed class Job
    {
        public readonly WGAudioLoad Load;
        public readonly WGGatedAudioStream Stream = new();
        public AudioStream? Audio;
        public string? Error;

        public Job(WGAudioLoad load)
        {
            Load = load;
        }
    }

    private readonly Dictionary<ResPath, WGAudioLoad> _requested = new();
    private readonly Queue<WGAudioLoad> _queue = new();
    private readonly List<(AudioStream Audio, EntityUid? Player)> _leaving = new();
    private Job? _job;
    private bool _down;

    public override void Shutdown()
    {
        base.Shutdown();
        _down = true;
        _queue.Clear();
        if (_job is { } job)
        {
            job.Stream.Cancel();
            job.Stream.WaitDone();
            job.Audio?.Dispose();
            _job = null;
        }

        foreach (var (audio, _) in _leaving)
        {
            audio.Dispose();
        }

        _leaving.Clear();
    }

    /// <summary>Queues an Ogg file to be decoded and cached for good, where playing it by path finds it; once is enough.</summary>
    public void Request(ResPath path)
    {
        if (_requested.ContainsKey(path))
            return;

        var load = new WGAudioLoad(path) { Ready = IsCached(path) };
        _requested.Add(path, load);
        if (!load.Ready)
            _queue.Enqueue(load);
    }

    /// <summary>Whether a requested file can be played without a wait. One that failed to load counts, so it can't hold anything up.</summary>
    public bool IsReady(ResPath path)
    {
        return _requested.TryGetValue(path, out var load) && load.Ready;
    }

    /// <summary>Queues an Ogg file to be decoded for the caller alone, who must <see cref="Release"/> it.</summary>
    public WGAudioLoad Load(ResPath path)
    {
        var load = new WGAudioLoad(path) { Lent = true };
        _queue.Enqueue(load);
        return load;
    }

    /// <summary>Gives back a file from <see cref="Load"/>: its memory is freed once the audio entity playing it is gone.</summary>
    public void Release(WGAudioLoad load, EntityUid? player)
    {
        load.Released = true;
        if (_job?.Load == load)
            _job.Stream.Cancel();
        if (load.Audio is not { } audio)
            return;

        load.Audio = null;
        // Shutting down, the entities have gone already and no frame will come to do it.
        if (_down)
            audio.Dispose();
        else
            _leaving.Add((audio, player));
    }

    private bool IsCached(ResPath path)
    {
        return _cache.GetAllResources<AudioResource>().Any(r => r.Key == path);
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        // OpenAL can't delete a buffer that a source still holds, so each waits for its entity to go.
        for (var i = _leaving.Count - 1; i >= 0; i--)
        {
            var (audio, player) = _leaving[i];
            if (player != null && !Deleted(player))
                continue;

            audio.Dispose();
            _leaving.RemoveAt(i);
        }

        if (_job is { } job)
        {
            job.Stream.LetFinish();
            if (!job.Stream.Done)
                return;

            _job = null;
            if (job.Audio is { } loaded)
                Finish(job.Load, loaded);
            else if (!job.Load.Released)
                Log.Error($"Couldn't preload {job.Load.Path}: {job.Error}");

            job.Load.Ready = true;
            // The next one starts next frame, so no frame has two of them to finish.
            return;
        }

        while (_queue.TryDequeue(out var load))
        {
            // Given back, or played by something else, before its turn came.
            if (load.Released || !load.Lent && IsCached(load.Path))
            {
                load.Ready = true;
                continue;
            }

            Start(load);
            return;
        }
    }

    private void Finish(WGAudioLoad load, AudioStream audio)
    {
        if (load.Lent && !load.Released)
            load.Audio = audio;
        else if (load.Lent || IsCached(load.Path))
            // Nobody wants it now, or the engine decoded it meanwhile; replacing that one would leak it.
            audio.Dispose();
        else
            _cache.CacheResource(load.Path, new AudioResource(audio));
    }

    private void Start(WGAudioLoad load)
    {
        var job = new Job(load);
        _job = job;
        var audio = _audio;
        var cache = _cache;
        Task.Run(() =>
        {
            try
            {
                using (var file = cache.ContentFileRead(load.Path))
                {
                    job.Stream.Fill(file.CopyToArray());
                }

                job.Audio = audio.LoadAudioOggVorbis(job.Stream, load.Path.ToString());
            }
            catch (Exception e)
            {
                job.Error = e.ToString();
            }
            finally
            {
                job.Stream.Finished();
            }
        });
    }
}

/// <summary>An audio file being decoded by <see cref="WGAudioPreloadSystem"/>, or done.</summary>
public sealed class WGAudioLoad
{
    public readonly ResPath Path;

    /// <summary>Whether it is done with, failed or not.</summary>
    public bool Ready;

    /// <summary>The decoded audio of a lent file; null until it is ready, if it failed, and once it is given back.</summary>
    public AudioStream? Audio;

    /// <summary>Whether it is the caller's to give back, rather than cached for good.</summary>
    public bool Lent;

    public bool Released;

    public WGAudioLoad(ResPath path)
    {
        Path = path;
    }
}

/// <summary>An audio file in memory whose reader can only finish while the main thread waits for it (see the Audio README).</summary>
public sealed class WGGatedAudioStream : Stream
{
    private readonly object _lock = new();
    private byte[] _data;
    private int _position;
    private bool _seenEnd;
    private bool _rewound;
    private bool _parked;
    private bool _finishing;
    private bool _done;
    private bool _cancelled;

    public WGGatedAudioStream(byte[]? data = null)
    {
        _data = data ?? Array.Empty<byte>();
    }

    /// <summary>Whether the reader has finished or failed.</summary>
    public bool Done
    {
        get
        {
            lock (_lock)
            {
                return _done;
            }
        }
    }

    /// <summary>Whether the reader finished without the main thread waiting for it, which a full decode must never do.</summary>
    public bool Unattended { get; private set; }

    /// <summary>Reader thread: gives the stream its file, before anything is read.</summary>
    public void Fill(byte[] data)
    {
        _data = data;
    }

    /// <summary>Main thread: lets a reader held at the end go, and waits until it is done or back to read more.</summary>
    public void LetFinish()
    {
        lock (_lock)
        {
            if (!_parked)
                return;

            _parked = false;
            _finishing = true;
            Monitor.PulseAll(_lock);
            while (_finishing && !_done)
            {
                Monitor.Wait(_lock);
            }
        }
    }

    /// <summary>Reader thread: the file has been decoded and registered, or has failed.</summary>
    public void Finished()
    {
        lock (_lock)
        {
            Unattended = !_finishing && !_cancelled;
            _done = true;
            Monitor.PulseAll(_lock);
        }
    }

    /// <summary>Main thread: waits for the reader to finish or fail, after <see cref="Cancel"/>.</summary>
    public void WaitDone()
    {
        lock (_lock)
        {
            while (!_done)
            {
                Monitor.Wait(_lock);
            }
        }
    }

    /// <summary>Main thread: gives up on the file, so the reader isn't held for ever.</summary>
    public void Cancel()
    {
        lock (_lock)
        {
            _cancelled = true;
            Monitor.PulseAll(_lock);
        }
    }

    /// <summary>The reader is back for more, so it wasn't finishing after all.</summary>
    private void Resume()
    {
        lock (_lock)
        {
            if (_cancelled)
                throw new IOException("Audio preload cancelled.");

            if (!_finishing)
                return;

            _finishing = false;
            Monitor.PulseAll(_lock);
        }
    }

    private void Hold()
    {
        lock (_lock)
        {
            _parked = true;
            while (_parked && !_cancelled)
            {
                Monitor.Wait(_lock);
            }

            if (_cancelled)
                throw new IOException("Audio preload cancelled.");
        }
    }

    public override int Read(Span<byte> buffer)
    {
        Resume();
        var count = Math.Min(buffer.Length, _data.Length - _position);
        if (count > 0)
            _data.AsSpan(_position, count).CopyTo(buffer);

        _position += count;
        if (_position < _data.Length)
            return count;

        // The decoder first runs to the end only to learn the file's length, and goes back to decode it.
        if (_rewound)
            Hold();
        _seenEnd = true;

        return count;
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        return Read(buffer.AsSpan(offset, count));
    }

    public override long Seek(long offset, SeekOrigin origin)
    {
        var from = origin switch
        {
            SeekOrigin.Begin => 0,
            SeekOrigin.Current => _position,
            _ => _data.Length,
        };
        Position = from + offset;
        return _position;
    }

    public override long Position
    {
        get => _position;
        set
        {
            _position = (int) Math.Clamp(value, 0, _data.Length);
            _rewound |= _seenEnd && _position < _data.Length;
        }
    }

    public override bool CanRead => true;
    public override bool CanSeek => true;
    public override bool CanWrite => false;
    public override long Length => _data.Length;

    public override void Flush()
    {
    }

    public override void SetLength(long value)
    {
        throw new NotSupportedException();
    }

    public override void Write(byte[] buffer, int offset, int count)
    {
        throw new NotSupportedException();
    }
}
