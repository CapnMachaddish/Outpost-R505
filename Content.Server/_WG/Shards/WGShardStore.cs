using System.Globalization;
using System.IO;
using System.Linq;
using Robust.Shared.ContentPack;
using Robust.Shared.Utility;

namespace Content.Server._WG.Shards;

/// <summary>
/// Where the zones' files are: a folder for each zone in the server's data folder. A new file is written beside the older
/// ones under another name, and only gets its own once all of it is on disk.
/// </summary>
public sealed class WGShardStore(IWritableDirProvider disk)
{
    private const string Unfinished = ".tmp";
    private const string Stamp = "yyyyMMdd-HHmmss";
    private static readonly ResPath Root = new("/shards");
    private static readonly ResPath Clock = Root / "clock";
    private static readonly ResPath NewClock = Root / ("clock" + Unfinished);
    private int _count;

    private static ResPath Folder(Guid id) => Root / id.ToString("N");

    /// <summary>Starts a new file for a zone. It doesn't count until <see cref="Commit"/>.</summary>
    public WGShardWriter Write(Guid id, out string name)
    {
        var folder = Folder(id);
        disk.CreateDir(folder);

        // What a save that was cut off left behind.
        foreach (var left in disk.DirectoryEntries(folder).Where(f => f.EndsWith(Unfinished)).ToList())
        {
            Remove(id, left);
        }

        name = $"{DateTime.UtcNow.ToString(Stamp, CultureInfo.InvariantCulture)}-{_count++:000000}.yml.br";
        return new WGShardWriter(disk.Open(folder / (name + Unfinished), FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None));
    }

    /// <summary>Gives a file that was written to its end the name it is read by.</summary>
    public void Commit(Guid id, string name)
    {
        var path = Folder(id) / name;
        disk.Rename(Folder(id) / (name + Unfinished), path);
    }

    /// <summary>The whole files a zone has.</summary>
    public HashSet<string> Files(Guid id)
    {
        return disk.IsDir(Folder(id))
            ? disk.DirectoryEntries(Folder(id)).Where(name => !name.EndsWith(Unfinished)).ToHashSet()
            : new HashSet<string>();
    }

    /// <summary>The zones that have a folder. The one the server practises with isn't one of them.</summary>
    public List<Guid> Folders()
    {
        if (!disk.IsDir(Root))
            return new List<Guid>();

        return disk.DirectoryEntries(Root)
            .Select(name => Guid.TryParseExact(name, "N", out var id) ? id : Guid.Empty)
            .Where(id => id != Guid.Empty)
            .ToList();
    }

    /// <summary>How long ago a file was written, by its name. One whose name doesn't say counts as new.</summary>
    public static TimeSpan Age(string name, DateTime now) => WrittenAt(name) is { } written ? now - written : TimeSpan.Zero;

    /// <summary>When a file was written, by its name, or null if that doesn't say.</summary>
    public static DateTime? WrittenAt(string name)
    {
        return name.Length >= Stamp.Length && DateTime.TryParseExact(name[..Stamp.Length], Stamp, CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var written)
            ? written
            : null;
    }

    /// <summary>What the server's clock said when it was last written down, or null.</summary>
    public TimeSpan? ReadClock() => ReadClock(Clock) ?? ReadClock(NewClock);

    private TimeSpan? ReadClock(ResPath path)
    {
        if (!disk.Exists(path))
            return null;

        using var reader = new StreamReader(disk.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read));
        return TimeSpan.TryParseExact(reader.ReadToEnd(), "c", CultureInfo.InvariantCulture, out var time) ? time : null;
    }

    /// <summary>Writes the clock down. At any moment one of the two files is whole.</summary>
    public void WriteClock(TimeSpan time)
    {
        disk.CreateDir(Root);

        // The last server may have died between the two steps at the end. What it wrote then isn't to be written over
        // before there is another whole file.
        if (!disk.Exists(Clock) && disk.Exists(NewClock))
            disk.Rename(NewClock, Clock);

        using (var writer = new StreamWriter(disk.Open(NewClock, FileMode.Create, FileAccess.Write, FileShare.None)))
        {
            writer.Write(time.ToString("c", CultureInfo.InvariantCulture));
        }

        disk.Delete(Clock);
        disk.Rename(NewClock, Clock);
    }

    public Stream Read(Guid id, string name)
    {
        return disk.Open(Folder(id) / name, FileMode.Open, FileAccess.Read, FileShare.Read);
    }

    /// <summary>Deletes one file. A file somebody still has open is left for the next time.</summary>
    public void Remove(Guid id, string name)
    {
        try
        {
            disk.Delete(Folder(id) / name);
        }
        catch (IOException)
        {
        }
    }

    /// <summary>Deletes everything a zone has on disk.</summary>
    public void RemoveAll(Guid id)
    {
        try
        {
            if (disk.Exists(Folder(id)))
                disk.Delete(Folder(id));
        }
        catch (IOException)
        {
        }
    }
}
