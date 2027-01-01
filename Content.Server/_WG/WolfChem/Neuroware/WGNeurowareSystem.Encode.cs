using Content.Server.EntityEffects.Effects;
using Content.Shared._WG.WolfChem.Narcotics;
using Content.Shared.Chemistry.Reagent;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.WolfChem.Neuroware;

/// <summary>
/// What a blank can read: every reagent that doses a drug, and those a profile's <c>encodeFrom</c> names or that
/// metabolise into one. A bar drink holds no ethanol until a body breaks it down, so it reads in by what it would yield.
/// </summary>
public sealed partial class WGNeurowareSystem
{
    /// <summary>The level a unit of each reagent reads in as, through <c>encodeFrom</c>. Built on first use.</summary>
    private Dictionary<string, List<(ProtoId<WGDrugProfilePrototype> Profile, float PerUnit)>>? _encodes;

    private void InitializeEncode()
    {
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(args =>
        {
            if (args.WasModified<ReagentPrototype>() || args.WasModified<WGDrugProfilePrototype>())
                _encodes = null;
        });
    }

    /// <summary>The profiles a blank can read a reagent in as, with the level a unit gives each.</summary>
    private IEnumerable<(ProtoId<WGDrugProfilePrototype> Profile, float PerUnit)> Readable(string reagent)
    {
        foreach (var dose in _intox.Doses(reagent))
        {
            yield return dose;
        }

        if (!Encodes().TryGetValue(reagent, out var encodes))
            yield break;

        foreach (var encode in encodes)
        {
            yield return encode;
        }
    }

    private Dictionary<string, List<(ProtoId<WGDrugProfilePrototype> Profile, float PerUnit)>> Encodes()
    {
        if (_encodes != null)
            return _encodes;

        _encodes = new();
        foreach (var profile in _proto.EnumeratePrototypes<WGDrugProfilePrototype>())
        {
            if (profile.EncodeFrom.Count == 0)
                continue;

            foreach (var reagent in _proto.EnumeratePrototypes<ReagentPrototype>())
            {
                var perUnit = 0f;
                foreach (var (source, level) in profile.EncodeFrom)
                {
                    perUnit += level * (reagent.ID == source.Id ? 1f : YieldOf(reagent, source));
                }

                if (perUnit <= 0f)
                    continue;

                if (!_encodes.TryGetValue(reagent.ID, out var encodes))
                    _encodes[reagent.ID] = encodes = new();
                encodes.Add((profile.ID, perUnit));
            }
        }

        return _encodes;
    }

    /// <summary>Units of <paramref name="product"/> a unit of a reagent metabolises into in any body.</summary>
    private static float YieldOf(ReagentPrototype reagent, ProtoId<ReagentPrototype> product)
    {
        if (reagent.Metabolisms == null)
            return 0f;

        var yield = 0f;
        foreach (var entry in reagent.Metabolisms.Values)
        {
            var rate = entry.MetabolismRate.Float();
            if (rate <= 0f)
                continue;

            foreach (var effect in entry.Effects)
            {
                // A conditional effect is one species' or one dose's, not the drink's own strength.
                if (effect is AdjustReagent { Conditions: null or { Length: 0 } } adjust && adjust.Reagent == product.Id)
                    yield += adjust.Amount.Float() / rate;
            }
        }

        return yield;
    }
}
