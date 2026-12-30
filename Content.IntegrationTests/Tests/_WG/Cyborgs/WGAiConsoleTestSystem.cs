using Content.Shared._WG.Drydock;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Cyborgs;

/// <summary>Counts the berth light messages that reach a marked console, after every real check.</summary>
public sealed class WGAiConsoleTestSystem : EntitySystem
{
    public int Received;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGAiConsoleTestComponent, WGDrydockToggleBerthLightsMessage>(OnMessage);
    }

    private void OnMessage(EntityUid uid, WGAiConsoleTestComponent component, WGDrydockToggleBerthLightsMessage args)
    {
        Received++;
    }
}

/// <summary>Marks a console the counter watches, without changing how it works.</summary>
[RegisterComponent]
public sealed partial class WGAiConsoleTestComponent : Component;
