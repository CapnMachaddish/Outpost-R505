using System.IO;
using Nett;
using Robust.Shared.Configuration;

namespace Content.Server._WG.ConfigGuard;

/// <summary>Finds and checks the server's config file the way the engine does, but reports failures.</summary>
public static class WGConfigGuard
{
    private const string ConfigFileArg = "--config-file";
    private const string DefaultConfigFile = "server_config.toml";

    /// <summary>The config file the engine loads for these command-line arguments. Mirrors <c>BaseServer.Start</c>.</summary>
    public static string GetConfigPath(IReadOnlyList<string> args, string executableDir)
    {
        string? path = null;
        for (var i = 0; i < args.Count; i++)
        {
            switch (args[i])
            {
                // The last one wins, as in the engine's parser.
                case ConfigFileArg when i + 1 < args.Count:
                    path = args[++i];
                    break;
                // Options with a value, which must not be read as an option itself.
                case "--data-dir" or "--cvar" or "--mount-zip" or "--mount-dir" or "--loglevel":
                    i++;
                    break;
            }
        }

        return string.IsNullOrEmpty(path)
            ? Path.GetFullPath(Path.Combine(executableDir, DefaultConfigFile))
            : path;
    }

    /// <summary>Why the config file can't be loaded, or null if it loads or doesn't exist.</summary>
    public static Exception? GetConfigError(string path, IConfigurationManager cfg)
    {
        if (!File.Exists(path))
            return null;

        try
        {
            // The engine's own validation swallows syntax errors, so parse the file first.
            using (var file = File.OpenRead(path))
            {
                Toml.ReadStream(file);
            }

            // Throws on values no cvar can hold, such as arrays.
            using (var file = File.OpenRead(path))
            {
                cfg.ValidateTomlStream(file);
            }

            return null;
        }
        catch (Exception e)
        {
            return e;
        }
    }
}
