using Robust.Shared.Serialization;

namespace Content.Shared._WG.VerbHotkeys;

/// <summary>Runs the named verb on an entity, as picking it in the right click menu does.</summary>
[Serializable, NetSerializable]
public sealed class WGVerbHotkeyEvent(NetEntity target, string verb) : EntityEventArgs
{
    public readonly NetEntity Target = target;
    public readonly string Verb = verb;
}
