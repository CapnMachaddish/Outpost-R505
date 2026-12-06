namespace Content.Shared._WG.Wolfmed.Medical;

/// <summary>
/// Marks medical gear a first aid kit takes. Shared, so the client's copy of the kit whitelist matches the server's:
/// Healing, HealthAnalyzer and MedicalPatch are server components and a client whitelist drops them.
/// </summary>
[RegisterComponent]
public sealed partial class WolfmedKitItemComponent : Component;
