using System.IO;
using System.Linq;
using Robust.Shared.Configuration;
using Robust.Shared.ContentPack;

namespace Content.Server._WG.ConfigGuard;

/// <summary>Stops a server whose config file can't be loaded, before any content (and so the database) starts.</summary>
public sealed class WGConfigGuardEntryPoint : GameServer
{
    public override void PreInit()
    {
        // No user data directory means the engine was told to skip the config file too (integration tests).
        if (IoCManager.Resolve<IResourceManager>().UserData.RootDir == null)
            return;

        var cfg = IoCManager.Resolve<IConfigurationManager>();
        // The engine looks next to its own assemblies.
        var engineDir = Path.GetDirectoryName(typeof(IConfigurationManager).Assembly.Location)!;
        var path = WGConfigGuard.GetConfigPath(Environment.GetCommandLineArgs().Skip(1).ToArray(), engineDir);

        if (WGConfigGuard.GetConfigError(path, cfg) is not { } error)
            return;

        var message = $"Config file '{Path.GetFullPath(path)}' could not be loaded; refusing to start on default settings. {error.Message}";
        IoCManager.Resolve<ILogManager>().GetSawmill("config.guard").Fatal(message);

        // Unhandled, so the process exits with a failure code the watchdog reports.
        throw new InvalidOperationException(message, error);
    }
}
