namespace Content.Server._WG.Avali.Feathers;

/// <summary>Raised on the feathers' owner when someone, perhaps the owner, has preened one out.</summary>
[ByRefEvent]
public readonly record struct WGFeatherPreenedEvent(EntityUid Feather, EntityUid Preener);
