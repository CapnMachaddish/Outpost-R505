namespace Content.Server.NPC;

public sealed partial class NPCBlackboard
{
    private bool _wgShared;

    /// <summary>Save the planning state for rollback. Branches without effects share the same dictionary.</summary>
    internal NPCBlackboard WgCheckpoint()
    {
        _wgShared = true;
        var checkpoint = (NPCBlackboard) MemberwiseClone();
        checkpoint.ReadOnly = false;
        return checkpoint;
    }

    private void WgBeforeWrite()
    {
        if (!_wgShared)
            return;

        _blackboard = new Dictionary<string, object>(_blackboard);
        _wgShared = false;
    }

    private bool WgClearShared()
    {
        if (!_wgShared)
            return false;

        _blackboard = new Dictionary<string, object>();
        _wgShared = false;
        return true;
    }
}
