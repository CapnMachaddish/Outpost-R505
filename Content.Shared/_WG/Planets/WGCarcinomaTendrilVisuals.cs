using Robust.Shared.Serialization;

namespace Content.Shared._WG.Planets;

/// <summary>Visible damage on the growth holding a hull to Carcinoma.</summary>
[Serializable, NetSerializable]
public enum WGCarcinomaTendrilVisuals : byte
{
    /// <summary>One of the two hooks has torn away.</summary>
    Torn,
}
