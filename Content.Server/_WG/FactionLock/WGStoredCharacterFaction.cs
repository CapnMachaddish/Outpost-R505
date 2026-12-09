namespace Content.Server._WG.FactionLock;

/// <summary>A character slot's stored faction lock summary for admin inspection and updates.</summary>
public sealed record WGStoredCharacterFaction(int Slot, int ProfileId, string CharacterName, string? Faction);
