namespace Content.Shared._WG.Cooking;

/// <summary>
/// A storage item that goes into bags by its own size alone. Others are refused by a bag that takes nothing bigger than
/// they do, which stops bags being nested; give this only to a kit whose whitelist keeps bags, itself included, out.
/// </summary>
[RegisterComponent]
public sealed partial class WGStowableKitComponent : Component;
