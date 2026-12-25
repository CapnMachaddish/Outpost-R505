using System.IO.Compression;
using System.Reflection;
using System.Runtime.Loader;
using System.Security.Cryptography;
using System.Text.Json;
using System.Xml.Linq;

namespace OfficialEngineCheck;

/// <summary>
/// Checks that a packaged client loads on the official engine release players run, rather than on Lupine.
/// </summary>
public static class Program
{
    private const string ManifestUrl = "https://robust-builds.cdn.spacestation14.com/manifest.json";
    private const string Platform = "linux-x64";
    private const int DownloadAttempts = 3;
    private const int MaxAnnotations = 10;

    public static async Task<int> Main(string[] args)
    {
        if (args.Length != 2)
        {
            Console.Error.WriteLine("Usage: OfficialEngineCheck <SS14.Client.zip> <Robust.Engine.Version.props>");
            return 2;
        }

        var work = Directory.CreateTempSubdirectory("official-engine-").FullName;
        try
        {
            var engineDir = Path.Combine(work, "engine");
            var contentDir = Path.Combine(work, "content");

            var version = XDocument.Load(args[1]).Descendants("Version").Single().Value.Trim();
            version = await DownloadEngine(version, engineDir);

            var assemblies = ExtractAssemblies(args[0], contentDir);
            if (assemblies.Count == 0)
                throw new InvalidOperationException($"{args[0]} has no assemblies in it.");

            var errors = Check(engineDir, contentDir, assemblies);
            if (errors.Count == 0)
            {
                Console.WriteLine($"The client loads on the official engine {version}.");
                return 0;
            }

            Console.WriteLine($"The client does not load on the official engine {version}:");
            for (var i = 0; i < errors.Count; i++)
            {
                Console.WriteLine(i < MaxAnnotations ? $"::error title=Official engine {version}::{Escape(errors[i])}" : errors[i]);
            }

            Console.WriteLine("Client and Shared code can't use what only Lupine has. See Docs/_WG/Engine/README.md.");
            return 1;
        }
        finally
        {
            Directory.Delete(work, true);
        }
    }

    /// <summary>
    /// Downloads and unpacks an official client, and returns its version. Follows redirects as the launcher does.
    /// </summary>
    private static async Task<string> DownloadEngine(string version, string target)
    {
        using var http = new HttpClient();
        using var manifest = JsonDocument.Parse(await Download(http, ManifestUrl));

        JsonElement build;
        var seen = new HashSet<string>();
        while (true)
        {
            if (!seen.Add(version))
                throw new InvalidOperationException($"The official build manifest redirects {version} to itself.");

            if (!manifest.RootElement.TryGetProperty(version, out build))
                throw new InvalidOperationException($"The official build manifest has no engine {version}, so players can't get it.");

            if (!build.TryGetProperty("redirect", out var redirect) || redirect.GetString() is not { } next)
                break;

            Console.WriteLine($"Engine {version} is redirected to {next}.");
            version = next;
        }

        var platform = build.GetProperty("platforms").GetProperty(Platform);
        var url = platform.GetProperty("url").GetString()!;
        var expected = platform.GetProperty("sha256").GetString()!;

        Console.WriteLine($"Downloading {url}");
        var data = await Download(http, url);
        var actual = Convert.ToHexString(SHA256.HashData(data));
        if (!actual.Equals(expected, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"{url} has SHA-256 {actual}, but the manifest lists {expected}.");

        using var zip = new ZipArchive(new MemoryStream(data));
        zip.ExtractToDirectory(target);
        return version;
    }

    private static async Task<byte[]> Download(HttpClient http, string url)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await http.GetByteArrayAsync(url);
            }
            catch (Exception e) when (attempt < DownloadAttempts && e is HttpRequestException or TaskCanceledException)
            {
                Console.WriteLine($"Attempt {attempt} to download {url} failed: {e.Message}");
                await Task.Delay(TimeSpan.FromSeconds(5 * attempt));
            }
        }
    }

    private static List<string> ExtractAssemblies(string clientZip, string target)
    {
        Directory.CreateDirectory(target);
        var paths = new List<string>();
        using var zip = ZipFile.OpenRead(clientZip);
        foreach (var entry in zip.Entries)
        {
            if (entry.FullName != $"Assemblies/{entry.Name}" || !entry.Name.EndsWith(".dll"))
                continue;

            var path = Path.Combine(target, entry.Name);
            entry.ExtractToFile(path);
            paths.Add(path);
        }

        return paths;
    }

    /// <summary>
    /// Runs the official engine's assembly check on each assembly, then loads their types against its files.
    /// </summary>
    private static List<string> Check(string engineDir, string contentDir, List<string> assemblies)
    {
        AssemblyLoadContext.Default.Resolving += (context, name) =>
        {
            foreach (var dir in new[] { engineDir, contentDir })
            {
                var path = Path.Combine(dir, $"{name.Name}.dll");
                if (File.Exists(path))
                    return context.LoadFromAssemblyPath(path);
            }

            return null;
        };

        var shared = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(engineDir, "Robust.Shared.dll"));
        var sawmillType = shared.GetType("Robust.Shared.Log.ISawmill", true)!;
        var checkerType = shared.GetType("Robust.Shared.ContentPack.AssemblyTypeChecker", true)!;
        var directories = checkerType.GetField("EngineModuleDirectories")
                          ?? throw new MissingFieldException(checkerType.FullName, "EngineModuleDirectories");
        var check = checkerType.GetMethod("CheckAssembly", [typeof(Stream)])
                    ?? throw new MissingMethodException(checkerType.FullName, "CheckAssembly");

        var errors = new List<string>();
        foreach (var path in assemblies)
        {
            Console.WriteLine($"Checking {Path.GetFileName(path)}");
            var sawmill = DispatchProxy.Create(sawmillType, typeof(SawmillProxy));
            var checker = Activator.CreateInstance(checkerType, sawmill)!;
            // Where the check finds the other content assemblies.
            directories.SetValue(checker, new[] { contentDir });

            using var stream = File.OpenRead(path);
            if ((bool) check.Invoke(checker, [stream])!)
                continue;

            var logged = ((SawmillProxy) sawmill).Errors;
            errors.AddRange(logged.Count > 0 ? logged.Distinct() : [$"{Path.GetFileName(path)} was refused with no reason."]);
        }

        // The check reads method bodies. Loading the types also finds an interface or base class that differs.
        foreach (var path in assemblies)
        {
            try
            {
                AssemblyLoadContext.Default.LoadFromAssemblyPath(path).GetTypes();
            }
            catch (ReflectionTypeLoadException e)
            {
                errors.AddRange(e.LoaderExceptions.OfType<Exception>()
                    .Select(x => $"{Path.GetFileName(path)}: {x.Message}")
                    .Distinct());
            }
        }

        return errors;
    }

    /// <summary>
    /// Escapes a message for a GitHub workflow command.
    /// </summary>
    private static string Escape(string message)
    {
        return message.Replace("%", "%25").Replace("\r", "%0D").Replace("\n", "%0A");
    }
}

/// <summary>
/// Stands in for the engine's logger and keeps the errors it is given.
/// </summary>
public class SawmillProxy : DispatchProxy
{
    public readonly List<string> Errors = [];

    protected override object? Invoke(MethodInfo? method, object?[]? args)
    {
        if (method!.Name is "Error" or "Fatal" && args is [string message, ..])
        {
            // The check logs from several threads.
            lock (Errors)
            {
                Errors.Add(message);
            }
        }

        var result = method.ReturnType;
        return result.IsValueType && result != typeof(void) ? Activator.CreateInstance(result) : null;
    }
}
