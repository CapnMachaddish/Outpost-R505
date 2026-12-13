namespace Content.Server._WG.Augments;

/// <summary>The character slot a player spawned from and its mind.</summary>
public sealed record WGAugmentSpawnSlot(int Slot, EntityUid Mind);
