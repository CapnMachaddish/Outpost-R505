using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Content.Client.Harness.Protocol;
using Content.Client.Viewport;
using Robust.Client.Graphics;
using Robust.Shared.Utility;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Png;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;

namespace Content.Client.Harness;

// Pictures and frame recordings.
public sealed partial class HarnessCommands
{
    // Frames being written at once. Past this the disk is behind, and a frame is dropped rather than kept in memory.
    private const int MaxPending = 24;

    private static readonly PngEncoder Fast = new() { CompressionLevel = PngCompressionLevel.BestSpeed };

    private Recording? _recording;

    private IEnumerator<object?> Shot(CommandLine line)
    {
        var name = FileName(line.Need("a name for the picture"));
        var (world, crop) = View(line);
        var file = _shots / $"{name}.png";
        Task<(int, int)>? saving = null;
        Capture(world, image => saving = Task.Run(() => Save(image, file, crop)));

        var end = _timing.RealTime + TimeSpan.FromSeconds(20);
        while (saving is not { IsCompleted: true })
        {
            if (_timing.RealTime > end)
                throw new HarnessException("no picture came back in 20 s; is the window minimized?");

            yield return null;
        }

        var (width, height) = saving.GetAwaiter().GetResult();
        yield return new { file = $"shots/{name}.png", size = new[] { width, height } };
    }

    private static string FileName(string name)
    {
        return CommandLine.IsValidName(name)
            ? name
            : throw new HarnessException($"'{name}' is not a picture name: use letters, digits, - and _, 32 at most");
    }

    // The whole window, the game view, or one control.
    private (bool World, Rectangle? Crop) View(CommandLine line)
    {
        var view = line.Next() ?? "ui";
        switch (view)
        {
            case "world":
                return (true, null);
            case "ui" when line.Rest.Length == 0:
                return (false, null);
            case "ui":
                var rect = UiSelector.Parse(line.NeedRest("a selector")).One(_ui.Snapshot()).Rect;
                var crop = Rectangle.Intersect(new Rectangle(rect[0], rect[1], rect[2], rect[3]),
                    new Rectangle(0, 0, _clyde.ScreenSize.X, _clyde.ScreenSize.Y));
                if (crop.Width <= 0 || crop.Height <= 0)
                    throw new HarnessException("that control is outside the window");

                return (false, crop);
            default:
                throw new HarnessException($"'{view}' is not ui or world");
        }
    }

    private void Capture(bool world, Action<Image> taken)
    {
        if (!world)
        {
            _clyde.Screenshot(ScreenshotType.Final, image => taken(image));
            return;
        }

        if (_states.CurrentState is not IMainViewportState state)
            throw new HarnessException("there is no game view here");

        // The viewport hands one picture to everyone who asked in the same frame, and each of them disposes of theirs.
        state.Viewport.Viewport.Screenshot(image => taken(image.Clone(_ => { })));
    }

    private (int, int) Save(Image image, ResPath file, Rectangle? crop, PngEncoder? encoder = null)
    {
        using (image)
        {
            if (crop is { } box)
                image.Mutate(c => c.Crop(box));

            using var stream = _resources.UserData.Open(file, FileMode.Create, FileAccess.Write, FileShare.None);
            image.Save(stream, encoder ?? new PngEncoder());
            return (image.Width, image.Height);
        }
    }

    private IEnumerator<object?> Record(CommandLine line)
    {
        var name = line.Need("a name for the recording, stop or status");
        if (name is "stop" or "status")
        {
            if (_recording is not { } current)
                throw new HarnessException("nothing has been recorded");

            if (name == "stop")
                current.End = _timing.RealTime;

            while (name == "stop" && current.Busy)
            {
                yield return null;
            }

            yield return current.Report();
            yield break;
        }

        if (_recording is { Busy: true })
            throw new HarnessException($"still recording {_recording.Name}");

        var seconds = line.Number("the seconds to record");
        if (seconds is <= 0 or > 120)
            throw new HarnessException("a recording is up to 120 seconds long");

        var fps = line.Rest.Length > 0 && char.IsAsciiDigit(line.Rest[0]) ? line.Number("the frames a second") : 20;
        if (fps is < 1 or > 60)
            throw new HarnessException("the frames a second are from 1 to 60");

        var (world, crop) = View(line);
        var folder = _shots / FileName(name);
        if (_resources.UserData.IsDir(folder))
        {
            foreach (var old in _resources.UserData.DirectoryEntries(folder).ToList())
            {
                _resources.UserData.Delete(folder / old);
            }
        }

        _resources.UserData.CreateDir(folder);
        var now = _timing.RealTime;
        _recording = new Recording(name, folder, world, crop, fps, now, now + TimeSpan.FromSeconds(seconds));
        yield return _recording.Report();
    }

    private void RecordFrame()
    {
        if (_recording is not { } recording)
            return;

        recording.Pending.RemoveAll(t => t.IsCompleted);
        var now = _timing.RealTime;
        if (now >= recording.End)
        {
            recording.Over = true;
            return;
        }

        // Frames are numbered by the clock, so a slow client leaves a gap to fill and not a clip that plays too fast.
        var slot = (int) ((now - recording.Start).TotalSeconds * recording.Fps);
        if (slot <= recording.Slot)
            return;

        recording.Slot = slot;
        if (recording.Pending.Count >= MaxPending)
        {
            recording.Dropped++;
            return;
        }

        try
        {
            recording.Asked++;
            Capture(recording.World, image =>
            {
                recording.Asked--;
                recording.Frames++;
                recording.Pending.Add(Task.Run(() => Save(image, recording.Folder / $"{slot:D5}.png", recording.Crop, Fast)));
            });
        }
        catch (HarnessException)
        {
            // The game view closed: the round ended or the client went back to the lobby.
            recording.Asked--;
            recording.End = now;
        }
    }

    private sealed class Recording(string name, ResPath folder, bool world, Rectangle? crop, float fps, TimeSpan start, TimeSpan end)
    {
        public readonly string Name = name;
        public readonly ResPath Folder = folder;
        public readonly bool World = world;
        public readonly Rectangle? Crop = crop;
        public readonly float Fps = fps;
        public readonly TimeSpan Start = start;
        public readonly List<Task> Pending = [];
        public TimeSpan End = end;
        public bool Over;
        public int Slot = -1;
        public int Asked;
        public int Frames;
        public int Dropped;

        public bool Busy => !Over || Asked > 0 || Pending.Exists(t => !t.IsCompleted);

        public object Report() => new
        {
            folder = $"shots/{Name}",
            recording = Busy,
            fps = Fps,
            frames = Frames,
            expected = Slot + 1,
            dropped = Dropped,
        };
    }
}
