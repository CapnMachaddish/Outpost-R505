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
    private static readonly ResPath Root = new("/shards");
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

        name = $"{DateTime.UtcNow:yyyyMMdd-HHmmss}-{_count++:000000}.yml.br";
        return new WGShardWriter(disk.Open(folder / (name + Unfinished), FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None));
    }

    /// <summary>Gives a file that was written to its end the name it is read by.</summary>
    public void Commit(Guid id, string name)
    {
        var path = Folder(id) / name;
        disk.Rename(Folder(id) / (name + Unfinished), path);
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
