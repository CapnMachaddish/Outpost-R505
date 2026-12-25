using System.Diagnostics;
using System.IO.Compression;
using Robust.Packaging;
using Robust.Packaging.AssetProcessing;
using Robust.Packaging.AssetProcessing.Passes;
using Robust.Packaging.Utility;
using Robust.Shared.Timing;

namespace Content.Packaging;

public static class ClientPackaging
{
    // WOLFGATE(Ci) START: the client download leaves its debug files out; the server package keeps them
    private const string SymbolsFolder = "ClientSymbols";

    private static readonly string[] ClientAssemblies = ["Content.Client", "Content.Shared", "Content.Shared.Database"];
    // WOLFGATE END

    /// <summary>
    /// Be advised this can be called from server packaging during a HybridACZ build.
    /// </summary>
    public static async Task PackageClient(bool skipBuild, string configuration, IPackageLogger logger)
    {
        logger.Info("Building client...");

        if (!skipBuild)
        {
            await ProcessHelpers.RunCheck(new ProcessStartInfo
            {
                FileName = "dotnet",
                ArgumentList =
                {
                    "build",
                    Path.Combine("Content.Client", "Content.Client.csproj"),
                    "-c", configuration,
                    "--nologo",
                    "/v:m",
                    "/t:Rebuild",
                    "/p:FullRelease=true",
                    "/m"
                }
            });
        }

        logger.Info("Packaging client...");

        var sw = RStopwatch.StartNew();
        {
            await using var zipFile =
                File.Open(Path.Combine("release", "SS14.Client.zip"), FileMode.Create, FileAccess.ReadWrite);
            using var zip = new ZipArchive(zipFile, ZipArchiveMode.Update);
            var writer = new AssetPassZipWriter(zip);

            await WriteResources("", writer, logger, default, includeSymbols: false); // WOLFGATE(Ci)
            await writer.FinishedTask;
        }

        logger.Info($"Finished packaging client in {sw.Elapsed}");

        // WOLFGATE(Ci) START: sizes for the log, and the debug files for server packages made before the client
        var clientZip = Path.Combine("release", "SS14.Client.zip");
        using (var written = ZipFile.OpenRead(clientZip))
        {
            logger.Info($"SS14.Client.zip: {new FileInfo(clientZip).Length} bytes, " +
                        $"{written.Entries.Count(e => e.Name.EndsWith(".pdb"))} debug files");
        }

        foreach (var serverZip in Directory.EnumerateFiles("release", "SS14.Server_*.zip"))
        {
            WriteSymbols(serverZip, logger);
        }
        // WOLFGATE END
    }

    // WOLFGATE(Ci) START: keep the client's debug files in the server package of the same build
    /// <summary>
    /// Puts the packaged client's .pdb files into a server package, in a folder the server doesn't read.
    /// </summary>
    public static void WriteSymbols(string serverZip, IPackageLogger logger)
    {
        var entries = ClientAssemblies.Select(assembly => $"{SymbolsFolder}/{assembly}.pdb").ToHashSet();

        using (var zip = ZipFile.Open(serverZip, ZipArchiveMode.Update))
        {
            foreach (var entry in entries)
            {
                zip.GetEntry(entry)?.Delete();

                // Builds packaged with --skip-build may have none.
                var source = Path.Combine("bin", "Content.Client", Path.GetFileName(entry));
                if (File.Exists(source))
                    zip.CreateEntryFromFile(source, entry);
                else
                    logger.Warning($"No {source} to keep in {Path.GetFileName(serverZip)}");
            }
        }

        // Compressed sizes are only known once the archive is written.
        using var written = ZipFile.OpenRead(serverZip);
        var symbols = written.Entries.Where(e => entries.Contains(e.FullName)).ToList();
        logger.Info($"Kept {symbols.Count} client debug files in {Path.GetFileName(serverZip)}: " +
                    $"{symbols.Sum(e => e.Length)} bytes, {symbols.Sum(e => e.CompressedLength)} zipped");
    }
    // WOLFGATE END

    public static async Task WriteResources(
        string contentDir,
        AssetPass pass,
        IPackageLogger logger,
        CancellationToken cancel,
        bool includeSymbols = true) // WOLFGATE(Ci): a dev server's client keeps its debug files
    {
        var graph = new RobustClientAssetGraph();
        pass.Dependencies.Add(new AssetPassDependency(graph.Output.Name));

        var dropSvgPass = new AssetPassFilterDrop(f => f.Path.EndsWith(".svg"))
        {
            Name = "DropSvgPass",
        };
        dropSvgPass.AddDependency(graph.Input).AddBefore(graph.PresetPasses);

        // WOLFGATE(Ci) START: leave the debug files out of the client download
        var dropSymbolsPass = new AssetPassFilterDrop(f => !includeSymbols && f.Path.EndsWith(".pdb"))
        {
            Name = "DropSymbolsPass",
        };
        dropSymbolsPass.AddDependency(graph.Input).AddBefore(graph.PresetPasses);

        // AssetGraph.CalculateGraph([pass, dropSvgPass, ..graph.AllPasses], logger);
        AssetGraph.CalculateGraph([pass, dropSvgPass, dropSymbolsPass, ..graph.AllPasses], logger);
        // WOLFGATE END

        var inputPass = graph.Input;

        await RobustSharedPackaging.WriteContentAssemblies(
            inputPass,
            contentDir,
            "Content.Client",
            ClientAssemblies, // WOLFGATE(Ci): was the same three names written out
            cancel: cancel);

        // WOLFGATE(GameHub): game data under GameData reaches players through the in-game download
        await RobustClientPackaging.WriteClientResources(contentDir, inputPass, new HashSet<string> { "GameData" }, cancel);

        // WOLFGATE START: ship the licence texts and legal notes in the client zip
        foreach (var licenseFile in new[]
                 {
                     "LICENSES/AGPL-3.0-or-later.txt",
                     "LICENSES/LicenseRef-Starlight.txt",
                     "LICENSES/MIT.txt",
                     "LICENSES/MPL-2.0.txt",
                     "LEGAL.md",
                     "README.md",
                 })
        {
            var fullPath = Path.Combine(contentDir, licenseFile);
            if (File.Exists(fullPath))
                inputPass.InjectFileFromDisk(licenseFile, fullPath);
        }
        // WOLFGATE END

        inputPass.InjectFinished();
    }
}
