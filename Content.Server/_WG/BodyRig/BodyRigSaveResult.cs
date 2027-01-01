using Content.Server.Database;

namespace Content.Server._WG.BodyRig;

/// <summary>
/// What saving a library entry came to: the saved row, or a loc id saying why there is none, with the encoded size of a
/// body refused as too large.
/// </summary>
public readonly record struct BodyRigSaveResult(WolfgateBodyRigEntry? Entry, string? Error, int Size = 0)
{
    public static BodyRigSaveResult Fail(string error, int size = 0)
    {
        return new BodyRigSaveResult(null, error, size);
    }
}
