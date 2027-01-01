namespace Content.Client.Examine;

public sealed partial class ExamineSystem
{
    [Dependency] private SharedTransformSystem _wgTransform = default!;

    /// <summary>Whether what is examined is the examiner or something on them, however deep in their bags.</summary>
    private bool WgCarries(EntityUid examiner, EntityUid? examined)
    {
        return examined is { } item && (item == examiner || _wgTransform.ContainsEntity(examiner, item));
    }
}
