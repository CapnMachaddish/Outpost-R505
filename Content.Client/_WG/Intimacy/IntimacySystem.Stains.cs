using Content.Client._WG.Liquids;
using Content.Shared._WG.Intimacy;
using Content.Shared._WG.Liquids;

namespace Content.Client._WG.Intimacy;

public sealed partial class IntimacySystem
{
    [Dependency] private WGCoatingVisualsSystem _coatings = default!;
    private readonly Dictionary<EntityUid, TimeSpan> _marks = new();

    /// <summary>Renew only while the server is still authorizing this viewer.</summary>
    private void OnResidue(InteractionResidue residue)
    {
        if (!_consent.CanNameFluids() || !TryGetEntity(residue.Body, out var entity))
            return;

        var uid = entity.Value;
        var seed = uid.GetHashCode() & 255;
        _coatings.SetLocalStains(uid, LocalStain(residue.Skin, seed), LocalStain(residue.Face, seed + 31));
        _marks[uid] = _timing.CurTime + TimeSpan.FromSeconds(1.3);
    }

    private WGStain LocalStain(InteractionStain? stain, float seed)
    {
        if (stain is not { } mark)
            return default;

        var tint = mark.Clear ? Color.FromHex("#B3E3FF") : Color.FromHex("#FFFAE3");
        // Only a fresh splash crosses WGStain's threshold for dripping.
        var coverage = mark.WetSeconds > InteractionStain.DrySeconds - 6f ? 0.72f : mark.Clear ? 0.47f : 0.61f;
        return new WGStain(tint, WGFinish.Stain, coverage, seed, _timing.CurTime + TimeSpan.FromSeconds(mark.WetSeconds));
    }

    private void ExpireStains(bool all = false)
    {
        if (_marks.Count == 0)
            return;

        all |= !_consent.CanNameFluids();
        foreach (var (uid, until) in _marks)
        {
            if (!all && _timing.CurTime < until && Exists(uid))
                continue;
            _coatings.ClearLocalStains(uid);
            _marks.Remove(uid);
        }
    }
}
