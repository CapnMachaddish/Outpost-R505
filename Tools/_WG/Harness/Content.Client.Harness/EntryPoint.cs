using Content.Client.Harness.Protocol;
using Robust.Shared.Configuration;
using Robust.Shared.ContentPack;
using Robust.Shared.IoC;
using Robust.Shared.Log;
using Robust.Shared.Timing;

// A client with the sandbox on, which every released client is, leaves this assembly out.
[assembly: SkipIfSandboxed]

namespace Content.Client.Harness;

/// <summary>Starts the harness when the client was given a harness name.</summary>
public sealed class EntryPoint : GameClient
{
    private HarnessHost? _host;

    /// <inheritdoc/>
    public override void PostInit()
    {
        var name = IoCManager.Resolve<IConfigurationManager>().GetCVar(HarnessCVars.Name);
        if (name.Length == 0)
            return;

        if (!CommandLine.IsValidName(name))
        {
            Logger.GetSawmill("harness").Error($"'{name}' is not a harness name: use letters, digits, - and _.");
            return;
        }

        _host = new HarnessHost(name);
    }

    /// <inheritdoc/>
    public override void Update(ModUpdateLevel level, FrameEventArgs frameEventArgs)
    {
        if (level == ModUpdateLevel.FramePostEngine)
            _host?.Update();
    }

    /// <inheritdoc/>
    public override void Shutdown()
    {
        _host?.Shutdown();
    }
}
