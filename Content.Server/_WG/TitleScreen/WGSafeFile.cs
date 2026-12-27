using Robust.Shared.ContentPack;
using Robust.Shared.Utility;

namespace Content.Server._WG.TitleScreen;

/// <summary>Saves a small file so that a failure at any step leaves the last good copy readable.</summary>
/// <remarks>
/// The text goes to a ".tmp" file first; the old file moves to ".bak" while the new one is renamed in, and moves back if
/// that fails. A restart between the two renames finds the old file as ".bak", which <see cref="Pick"/> falls back to.
/// </remarks>
public static class WGSafeFile
{
    /// <summary>Writes <paramref name="text"/> to <paramref name="file"/>; throws, with the last good file kept, when it can't.</summary>
    public static void Write(IWritableDirProvider dir, ResPath file, string text)
    {
        var temp = Temp(file);
        var backup = Backup(file);
        dir.WriteAllText(temp, text);

        var hadFile = dir.Exists(file);
        if (hadFile)
        {
            // A backup left from an interrupted save is older than the file beside it.
            if (dir.Exists(backup))
                dir.Delete(backup);
            dir.Rename(file, backup);
        }

        try
        {
            dir.Rename(temp, file);
        }
        catch
        {
            if (hadFile)
                dir.Rename(backup, file);
            throw;
        }

        try
        {
            if (dir.Exists(backup))
                dir.Delete(backup);
        }
        catch
        {
            // The new file is in place; a leftover backup is only tidied on the next save.
        }
    }

    /// <summary>The copy to read back: the file, else the backup an interrupted save left; never an unfinished ".tmp".</summary>
    public static ResPath? Pick(IWritableDirProvider dir, ResPath file)
    {
        if (dir.Exists(file))
            return file;
        var backup = Backup(file);
        return dir.Exists(backup) ? backup : null;
    }

    private static ResPath Temp(ResPath file) => new($"{file}.tmp");

    private static ResPath Backup(ResPath file) => new($"{file}.bak");
}
