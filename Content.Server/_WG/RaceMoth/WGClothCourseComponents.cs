namespace Content.Server._WG.RaceMoth;

/// <summary>A dish made of cloth. It gives its meal buff and its comfort to a <see cref="WGClothEaterComponent"/> only.</summary>
[RegisterComponent]
public sealed partial class WGClothDishComponent : Component;

/// <summary>A body that gets something out of a dish made of cloth.</summary>
[RegisterComponent]
public sealed partial class WGClothEaterComponent : Component;
