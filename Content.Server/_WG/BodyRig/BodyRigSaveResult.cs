using Content.Server.Database;

namespace Content.Server._WG.BodyRig;

/// <summary>What saving a library entry came to: the saved row, or a loc id saying why there is none.</summary>
public readonly record struct BodyRigSaveResult(WolfgateBodyRigEntry? Entry, string? Error)
{
    public static BodyRigSaveResult Fail(string error)
    {
        return new BodyRigSaveResult(null, error);
    }
}
