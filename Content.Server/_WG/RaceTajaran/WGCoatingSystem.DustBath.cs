using Content.Shared._WG.Liquids;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Reagent;

namespace Content.Server._WG.Liquids;

public sealed partial class WGCoatingSystem
{
    /// <summary>How long new blood stays wet, as <see cref="Deposit"/> has it.</summary>
    private static readonly TimeSpan BloodDries = TimeSpan.FromSeconds(35);

    /// <summary>
    /// Rubs blood that is still fresh, or water, off a body's own skin or fur. What it wears isn't touched. Dried blood stays,
    /// also from under fresh. So do acid, fuel and whatever else was mixed in, and prints, DNA and bloody soles: this is a
    /// look, not a wash.
    /// </summary>
    public bool RubOffFresh(EntityUid body)
    {
        if (XenoAcid(body) || HasComp<WGAcidFilmComponent>(body) || !TryComp<WGCoatingComponent>(body, out var coat))
            return false;

        var mark = coat.Own;
        var rest = coat.Mixed;
        if (mark.Coverage <= 0f || mark.Finish is not (WGFinish.Blood or WGFinish.Water)
            || (mark.Finish == WGFinish.Blood ? coat.FreshUntil : mark.WetUntil) <= _time.CurTime
            || coat.IgnitionHeat > 0f && rest.Coverage <= 0f)
            return false;

        // Whatever else is in it stays as wet as it was. Dried blood alone is dry.
        var dried = mark.Finish == WGFinish.Blood ? coat.DriedBlood : 0f;
        var left = Math.Min(1f, dried + rest.Coverage);
        if (dried < rest.Coverage)
            coat.Reagent = coat.MixedReagent;
        else if (dried <= 0f)
            coat.Reagent = null;

        coat.Own = left <= 0f
            ? default
            : (dried >= rest.Coverage ? mark : rest) with
            {
                Coverage = left,
                Seed = mark.Seed,
                WetUntil = rest.Coverage > 0f ? mark.WetUntil : _time.CurTime,
            };
        coat.Blood = coat.DriedBlood = dried;
        coat.FreshUntil = default;
        Refresh(body);
        return true;
    }

    /// <summary>
    /// Keeps count of what is blood and what isn't, and of how much of the blood has dried, as a new coating joins the one that
    /// is there. What contact passes on is left to <see cref="NoteTransfer"/>, which knows how old it is.
    /// </summary>
    private void NoteDeposit(WGCoatingComponent coat, WGStain old, WGStain added, string? reagent, bool transferred)
    {
        if (old.Coverage <= 0f || Fades(old.Finish))
        {
            coat.Mixed = default;
            coat.MixedReagent = null;
            coat.FreshUntil = default;
            coat.Blood = coat.DriedBlood = 0f;
        }
        else
        {
            // Before new blood starts the clock again.
            coat.Blood = BloodIn(coat);
            coat.DriedBlood = DriedIn(coat);
        }

        if (transferred || Fades(added.Finish))
            return;

        if (added.Finish == WGFinish.Blood)
        {
            coat.Blood = Math.Min(1f, coat.Blood + added.Coverage);
            coat.FreshUntil = _time.CurTime + BloodDries;
        }
        else
            Mix(coat, added, reagent);
    }

    /// <summary>The blood in a stain. One from before the count was kept is all blood but for what is known to be mixed in.</summary>
    private static float BloodIn(WGCoatingComponent coat)
    {
        return coat.Blood > 0f || coat.Own.Finish != WGFinish.Blood
            ? coat.Blood
            : Math.Max(0f, coat.Own.Coverage - coat.Mixed.Coverage);
    }

    /// <summary>The part of it that has dried: all of it once the last new blood has.</summary>
    private float DriedIn(WGCoatingComponent coat)
    {
        return coat.FreshUntil <= _time.CurTime ? BloodIn(coat) : coat.DriedBlood;
    }

    /// <summary>
    /// A share of a stain has rubbed off on someone: the same share of its fresh blood, its dried blood and what is mixed into
    /// it goes along.
    /// </summary>
    private void NoteTransfer(EntityUid target, WGCoatingComponent source, float share)
    {
        if (!TryComp<WGCoatingComponent>(Surface(target), out var coat))
            return;

        coat.Blood = Math.Min(1f, coat.Blood + BloodIn(source) * share);
        coat.DriedBlood = Math.Min(coat.Blood, coat.DriedBlood + DriedIn(source) * share);
        if (source.FreshUntil > coat.FreshUntil)
            coat.FreshUntil = source.FreshUntil;
        if (source.Mixed.Coverage > 0f)
            Mix(coat, source.Mixed with { Coverage = source.Mixed.Coverage * share }, source.MixedReagent);
    }

    /// <summary>The same for the other chemicals in a splash that was mostly blood.</summary>
    private void NoteMixture(EntityUid target, Solution mixture)
    {
        if (!TryComp<WGCoatingComponent>(Surface(target), out var coat))
            return;

        foreach (var (id, amount) in mixture.Contents)
        {
            var finish = Chemistry.Reagents.GetValueOrDefault(id.Prototype)?.Finish ?? WGFinish.Stain;
            if (finish != WGFinish.Blood && !Fades(finish) && _proto.TryIndex<ReagentPrototype>(id.Prototype, out var reagent))
                Mix(coat, new WGStain(reagent.SubstanceColor.WithAlpha(1f), finish, amount.Float() / 18f, 0f, default), id.Prototype);
        }
    }

    /// <summary>The larger part gives its look, and the coverage adds up.</summary>
    private static void Mix(WGCoatingComponent coat, WGStain added, string? reagent)
    {
        var total = Math.Min(1f, coat.Mixed.Coverage + added.Coverage);
        if (added.Coverage >= coat.Mixed.Coverage)
        {
            coat.Mixed = added;
            coat.MixedReagent = reagent;
        }

        coat.Mixed = coat.Mixed with { Coverage = total };
    }

    /// <summary>A wash takes the same share of everything in a stain.</summary>
    private static void NoteWash(WGCoatingComponent coat, float left)
    {
        var share = Math.Max(0f, left / coat.Own.Coverage);
        coat.Blood = BloodIn(coat) * share;
        coat.DriedBlood *= share;
        coat.Mixed = left <= 0f ? default : coat.Mixed with { Coverage = coat.Mixed.Coverage * share };
        if (left <= 0f)
            coat.MixedReagent = null;
    }
}