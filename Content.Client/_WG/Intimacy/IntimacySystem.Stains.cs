using Content.Client._WG.Liquids;
using Content.Shared._WG.Intimacy;
using Content.Shared._WG.Liquids;

namespace Content.Client._WG.Intimacy;

public sealed partial class IntimacySystem
{
    [Dependency] private WGCoatingVisualsSystem _coatings = default!;
    private readonly Dictionary<EntityUid, Marks> _marks = new();

    /// <summary>What is on a body or a garment, and until when the server vouched for it. The two kinds come apart.</summary>
    private record struct Marks(InteractionStain? Skin, InteractionStain? Face, TimeSpan Until, InteractionStain? Urine, TimeSpan UrineUntil);

    /// <summary>Renew only while the server is still authorizing this viewer.</summary>
    private void OnResidue(InteractionResidue residue)
    {
        var urine = residue.Skin is { Urine: true };
        if (!(urine ? _consent.CanNameUrine() : _consent.CanNameFluids()) || !TryGetEntity(residue.Body, out var entity))
            return;

        var uid = entity.Value;
        var until = _timing.CurTime + TimeSpan.FromSeconds(1.3);
        var marks = _marks.GetValueOrDefault(uid);
        marks = urine
            ? marks with { Urine = residue.Skin, UrineUntil = until }
            : marks with { Skin = residue.Skin, Face = residue.Face, Until = until };
        _marks[uid] = marks;
        Paint(uid, marks);
    }

    private void Paint(EntityUid uid, Marks marks)
    {
        var seed = uid.GetHashCode() & 255;
        _coatings.SetLocalStains(uid, LocalStain(marks.Skin ?? marks.Urine, seed), LocalStain(marks.Face, seed + 31));
    }

    private WGStain LocalStain(InteractionStain? stain, float seed)
    {
        if (stain is not { } mark)
            return default;

        var tint = mark.Urine ? Color.FromHex("#D9BC5A") : mark.Clear ? Color.FromHex("#B3E3FF") : Color.FromHex("#FFFAE3");
        // Only a fresh splash crosses WGStain's threshold for dripping.
        var coverage = mark.WetSeconds > InteractionStain.DrySeconds - 6f ? 0.72f : mark.Clear ? 0.47f : 0.61f;
        return new WGStain(tint, WGFinish.Stain, coverage, seed, _timing.CurTime + TimeSpan.FromSeconds(mark.WetSeconds));
    }

    private void ExpireStains(bool all = false)
    {
        FadePuddles(all);
        if (_marks.Count == 0)
            return;

        all |= !_consent.CanNameFluids();
        var urine = !all && _consent.CanNameUrine();
        foreach (var (uid, marks) in _marks)
        {
            var left = marks;
            if (all || _timing.CurTime >= marks.Until)
                left = left with { Skin = null, Face = null };
            if (!urine || _timing.CurTime >= marks.UrineUntil)
                left = left with { Urine = null };
            if (left == marks && Exists(uid))
                continue;

            if (left is { Skin: null, Face: null, Urine: null } || !Exists(uid))
            {
                _coatings.ClearLocalStains(uid);
                _marks.Remove(uid);
                continue;
            }

            _marks[uid] = left;
            Paint(uid, left);
        }
    }
}
