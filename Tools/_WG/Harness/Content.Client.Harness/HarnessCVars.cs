using Robust.Shared.Configuration;

namespace Content.Client.Harness;

/// <summary>Settings of the agent harness.</summary>
[CVarDefs]
public static class HarnessCVars
{
    /// <summary>The channel this client listens on. The harness does nothing while it is empty.</summary>
    public static readonly CVarDef<string> Name =
        CVarDef.Create("wg.harness.name", "", CVar.CLIENTONLY);
}
