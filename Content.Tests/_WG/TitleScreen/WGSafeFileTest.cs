#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using Content.Server._WG.TitleScreen;
using NUnit.Framework;
using Robust.Shared.ContentPack;
using Robust.Shared.Utility;

namespace Content.Tests._WG.TitleScreen;

/// <summary>A failed save keeps the last good settings file, and a restart reads it back.</summary>
[TestFixture]
[TestOf(typeof(WGSafeFile))]
public sealed class WGSafeFileTest
{
    private static readonly ResPath File = new("/symphony/lobby/neon.json");

    /// <summary>A save replaces the file and leaves nothing beside it.</summary>
    [Test]
    public void SaveReplaces()
    {
        var dir = NewDir();
        WGSafeFile.Write(dir, File, "one");
        WGSafeFile.Write(dir, File, "two");
        Assert.Multiple(() =>
        {
            Assert.That(dir.ReadAllText(File), Is.EqualTo("two"));
            Assert.That(dir.Exists(new ResPath($"{File}.tmp")), Is.False);
            Assert.That(dir.Exists(new ResPath($"{File}.bak")), Is.False);
            Assert.That(WGSafeFile.Pick(dir, File), Is.EqualTo(File));
        });
    }

    /// <summary>When the new file can't be renamed in, the old one goes back and a restart reads it.</summary>
    [Test]
    public void FailedRenameKeepsTheLastSave()
    {
        var dir = NewDir();
        WGSafeFile.Write(dir, File, "good");
        dir.FailRenameTo = File;
        Assert.Throws<IOException>(() => WGSafeFile.Write(dir, File, "new"));
        Assert.That(dir.ReadAllText(File), Is.EqualTo("good"), "the old file is back in place");
        Assert.That(WGSafeFile.Pick(dir, File), Is.EqualTo(File));
    }

    /// <summary>A restart between the two renames finds the old file set aside, never the unfinished new one.</summary>
    [Test]
    public void InterruptedSaveReadsTheBackup()
    {
        var dir = NewDir();
        WGSafeFile.Write(dir, File, "good");
        // Where a crash after moving the old file aside would leave things.
        dir.Rename(File, new ResPath($"{File}.bak"));
        dir.WriteAllText(new ResPath($"{File}.tmp"), "unconfirmed");
        Assert.That(WGSafeFile.Pick(dir, File) is { } picked ? dir.ReadAllText(picked) : null, Is.EqualTo("good"));

        // The next save goes through and tidies up.
        WGSafeFile.Write(dir, File, "next");
        Assert.That(dir.ReadAllText(File), Is.EqualTo("next"));
        Assert.That(dir.Exists(new ResPath($"{File}.bak")), Is.False);
    }

    private static FlakyDir NewDir()
    {
        var dir = new FlakyDir();
        dir.CreateDir(File.Directory);
        return dir;
    }

    /// <summary>An in-memory directory whose rename onto one path fails, as a full disk or locked file would.</summary>
    private sealed class FlakyDir : IWritableDirProvider
    {
        private readonly VirtualWritableDirProvider _inner = new();

        /// <summary>The next rename onto this path throws, once.</summary>
        public ResPath? FailRenameTo { get; set; }

        public string? RootDir => _inner.RootDir;
        public void CreateDir(ResPath path) => _inner.CreateDir(path);
        public void Delete(ResPath path) => _inner.Delete(path);
        public bool Exists(ResPath path) => _inner.Exists(path);
        public (IEnumerable<ResPath> files, IEnumerable<ResPath> directories) Find(string pattern, bool recursive = true) =>
            _inner.Find(pattern, recursive);
        public IEnumerable<string> DirectoryEntries(ResPath path) => _inner.DirectoryEntries(path);
        public bool IsDir(ResPath path) => _inner.IsDir(path);
        public Stream Open(ResPath path, FileMode fileMode, FileAccess access, FileShare share) =>
            _inner.Open(path, fileMode, access, share);
        public IWritableDirProvider OpenSubdirectory(ResPath path) => _inner.OpenSubdirectory(path);
        public void OpenOsWindow(ResPath path) => _inner.OpenOsWindow(path);

        public void Rename(ResPath oldPath, ResPath newPath)
        {
            if (newPath == FailRenameTo)
            {
                FailRenameTo = null;
                throw new IOException("rename failed");
            }
            _inner.Rename(oldPath, newPath);
        }
    }
}
