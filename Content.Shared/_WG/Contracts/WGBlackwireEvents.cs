using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Contracts;

/// <summary>Finish reading a held PDA or scanning a restrained account holder.</summary>
[Serializable, NetSerializable]
public sealed partial class WGSkimDoAfterEvent : SimpleDoAfterEvent;

/// <summary>Finish processing a biometric scan while carrying the skimmer.</summary>
[Serializable, NetSerializable]
public sealed partial class WGProcessScanDoAfterEvent : SimpleDoAfterEvent;

/// <summary>Finish presenting a token to Rook.</summary>
[Serializable, NetSerializable]
public sealed partial class WGLaunderDoAfterEvent : SimpleDoAfterEvent;
