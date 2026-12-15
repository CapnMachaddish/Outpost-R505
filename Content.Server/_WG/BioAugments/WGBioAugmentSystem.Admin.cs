using System.Linq;
using Content.Shared._WG.BioAugments;
using Content.Shared._WG.Biotype;

namespace Content.Server._WG.BioAugments;

/// <summary>Pre-event DNA retained independently of the temporary host.</summary>
[RegisterComponent]
public sealed partial class WGBioTemporaryComponent : Component
{
    public string Original = "";
}

/// <summary>One validated change to apply independently to the live body and saved DNA.</summary>
internal readonly record struct WGBioEdit(string Command, string Mutation, int Value);

public sealed partial class WGBioAugmentSystem
{
    [Dependency] private SharedWGBiotypeSystem _biotype = default!;

    /// <summary>Report the live loadout and distinguish event bodies from the character that will be saved.</summary>
    internal string AdminStatus(EntityUid uid)
    {
        var account = _hardware.FindBioAccount(uid);
        var reserve = CompOrNull<WGBioHostComponent>(uid)?.Reserve;
        var state = reserve == null ? Loc.GetString("wg-bio-admin-none") :
            Loc.GetString("wg-bio-admin-state", ("state", reserve.Status(_proto, reserve.Rate(_proto))),
                ("seconds", reserve.EmptyTicks * 30),
                ("stages", string.Join(", ", reserve.Stages.OrderBy(pair => pair.Key)
                    .Select(pair => $"{pair.Key}={pair.Value}"))));
        return Loc.GetString("wg-bio-admin-report",
            ("target", uid), ("state", state),
            ("bank", account?.Profile.BankedGoo.ToString() ?? Loc.GetString("wg-bio-admin-no-bank")),
            ("scope", Loc.GetString(HasComp<WGBioTemporaryComponent>(uid) ? "wg-bio-admin-temporary" : "wg-bio-admin-live")));
    }

    /// <summary>Validate both destinations before changing either. An unrelated temporary grant must never leak into a save.</summary>
    internal string? AdminEdit(EntityUid uid, WGBioEdit edit, bool persist)
    {
        var account = _hardware.FindBioAccount(uid);
        if (edit.Command == WGBioCommand.Bank)
        {
            if (account == null)
                return "wg-bio-admin-no-profile";

            _hardware.SaveBio(account, account.Profile.BioAugments, edit.Value);
            return null;
        }

        if (persist && account == null)
            return "wg-bio-admin-no-profile";

        var host = CompOrNull<WGBioHostComponent>(uid);
        if (host is { Sleeping: true } || _mobs.IsDead(uid))
            return "wg-bio-admin-inactive";

        if (edit.Command is WGBioCommand.Add or WGBioCommand.All &&
            (_biotype.GetBiotype(uid) != WGBiotype.Organic || !_hardware.CanGrantBio(uid, account)))
            return "wg-bio-admin-incompatible";

        if (edit.Command == WGBioCommand.Serum)
        {
            if (host == null || host.Reserve.Stages.Count == 0)
                return "wg-bio-admin-no-reserve";

            host.Reserve.Fuel = edit.Value * WGBioReserve.Units;
            if (host.Reserve.Fuel > 0)
                host.Reserve.EmptyTicks = 0;
            Refresh(uid, host);
            return null;
        }

        var original = CaptureDna(uid);
        var live = host?.Reserve ?? new WGBioReserve();
        var saved = WGBioReserve.Read(original, _proto);
        if (edit.Command == WGBioCommand.Remove && !live.Stages.ContainsKey(edit.Mutation)
            && !(persist && saved.Stages.ContainsKey(edit.Mutation)))
            return "wg-bio-admin-missing";

        ApplyEdit(live, edit);
        if (persist)
        {
            ApplyEdit(saved, edit);
            original = saved.PackDna();
            _hardware.SaveBio(account!, original);
        }

        if (live.PackDna() == original)
            RemComp<WGBioTemporaryComponent>(uid);
        else
            EnsureComp<WGBioTemporaryComponent>(uid).Original = original;

        ApplyLiveReserve(uid, live, host);
        return null;
    }

    /// <summary>New admin hosts start ready to test. Changing an existing loadout never refills it.</summary>
    private void ApplyEdit(WGBioReserve state, WGBioEdit edit)
    {
        var first = state.Stages.Count == 0;
        switch (edit.Command)
        {
            case WGBioCommand.Add:
                state.Stages[edit.Mutation] = edit.Value;
                break;
            case WGBioCommand.All:
                foreach (var mutation in _proto.EnumeratePrototypes<WGBioAugmentPrototype>())
                    state.Stages[mutation.ID] = edit.Value;
                break;
            case WGBioCommand.Remove:
                state.Stages.Remove(edit.Mutation);
                break;
            case WGBioCommand.Clear:
                state.Stages.Clear();
                break;
        }

        if (first && state.Stages.Count > 0)
            state.Fuel = WGBioReserve.Capacity;
    }

    /// <summary>Preserve active cooldowns and upkeep ticks. Removing the last mutation also removes the HUD and sight effects.</summary>
    private void ApplyLiveReserve(EntityUid uid, WGBioReserve state, WGBioHostComponent? host)
    {
        if (host == null)
        {
            if (state.Stages.Count > 0)
                Restore(uid, state.Pack());
            else if (!HasComp<WGBioTemporaryComponent>(uid))
                RemComp<WGBioStatusComponent>(uid);
            return;
        }

        if (!state.Stages.ContainsKey(Surge))
            host.SurgeUntil = TimeSpan.Zero;
        if (!state.Stages.ContainsKey(Shell))
            host.Shell = 0;
        GrantAbilities(uid, host);
        Refresh(uid, host);
        if (state.Stages.Count != 0)
            return;

        // An empty owner-only status hides the HUD but keeps saved DNA incompatible with hardware.
        if (!HasComp<WGBioTemporaryComponent>(uid))
            RemComp<WGBioStatusComponent>(uid);
        RemComp<WGBioHostComponent>(uid);
    }
}
