using System.Linq;
using System.Numerics;
using Content.Client._WG.BioAugments;
using Content.Shared._WG.BioAugments;
using Content.Shared.Preferences;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Utility;

namespace Content.Client._WG.Augments.UI;

public sealed partial class WGAugmentEditor
{
    /// <summary>Apply a pending order to the editor copy. Confirmation goes through normal profile saving.</summary>
    public event Action<Dictionary<string, int>>? OnBioChanged;

    private int? _bioSlot;
    private EntityUid? _bioBody;
    private string? _liveState;
    /// <summary>Whether this slot belongs to a deployed character.</summary>
    public bool BioLocked { get; private set; }

    /// <summary>Associate the editor with the slot being viewed, independent of the current ghost or body.</summary>
    public void SetBioSlot(int? slot)
    {
        _bioSlot = slot;
        ReadDeployment();
    }

    private void ReadDeployment()
    {
        var deployment = _entities.System<WGBioOverlaySystem>().Deployment;
        BioLocked = _bioSlot != null && _bioSlot == deployment.Slot;
        _bioBody = BioLocked && deployment.Body is { } body ? _entities.GetEntity(body) : null;
        _liveState = _entities.TryGetComponent<WGBioStatusComponent>(_bioBody, out var status) ? status.State : null;
    }

    private bool _biological;
    private readonly Button _cyberButton = new() { HorizontalExpand = true, ToggleMode = true };
    private readonly Button _bioButton = new() { HorizontalExpand = true, ToggleMode = true };

    /// <summary>Refresh the view when a deployment or its live reserve changes.</summary>
    public void UpdateLiveBio()
    {
        var locked = BioLocked;
        var previous = _liveState;
        ReadDeployment();
        if (_profile == null || locked == BioLocked && previous == _liveState)
            return;

        RebuildLoadout();
        if (locked != BioLocked || _biological)
            RebuildPart();
    }

    private WGBioOrder? BioQuote(HumanoidCharacterProfile profile) =>
        WGBioOrder.Quote(profile, _proto);

    /// <summary>What the bioaugments ordered on this page cost.</summary>
    public int BioCost => _profile == null ? 0 : BioQuote(_profile)?.Credits ?? 0;

    private Control BioFilter()
    {
        _cyberButton.Text = Loc.GetString("wg-augments-cyberware");
        _bioButton.Text = Loc.GetString("wg-bio-tab");
        _cyberButton.OnPressed += _ => ShowBio(false);
        _bioButton.OnPressed += _ => ShowBio(true);
        // One above the other where the column is too narrow for both.
        return new WrapContainer { SeparationOverride = 4, CrossSeparationOverride = 4, Children = { _cyberButton, _bioButton } };
    }

    private void ShowBio(bool enabled)
    {
        _biological = enabled;
        RebuildLoadout();
        _partScroll.SetScrollValue(Vector2.Zero);
        RebuildPart();
    }

    private static Button BioButton(string text, Action action, bool disabled = false)
    {
        var button = new Button { Text = text, Disabled = disabled, HorizontalExpand = true };
        button.OnPressed += _ => action();
        return button;
    }

    /// <summary>Each persistent chemical gets its own balance and projected spending row.</summary>
    private readonly record struct ChemicalRow(LocId Name, SpriteSpecifier Icon, int Bank, int Cost);

    private IEnumerable<ChemicalRow> Chemicals(HumanoidCharacterProfile profile, WGBioOrder quote)
    {
        yield return new ChemicalRow(WGBankedChemical.BlackGoo.Name,
            new SpriteSpecifier.Rsi(new ResPath("_WG/BioAugments/implants.rsi"), "goo"), profile.BankedGoo, quote.GooCost);
        if (_biological || profile.BankedIchor > 0 || quote.IchorCost > 0)
            yield return new ChemicalRow(WGBankedChemical.Ichor.Name,
                new SpriteSpecifier.Rsi(new ResPath("_WG/BioAugments/implants.rsi"), "ichor"), profile.BankedIchor, quote.IchorCost);
    }

    /// <summary>Preview the next spawn and itemize all banked doses spent on this save.</summary>
    private bool BioLoadout(HumanoidCharacterProfile profile, WGBioOrder? quote)
    {
        if (quote == null)
        {
            _loadout.AddChild(_theme.Wrapped(Loc.GetString("wg-bio-unavailable"), _theme.Bad));
            _loadout.AddChild(BioButton(Loc.GetString("wg-bio-cancel"), () => OnBioChanged?.Invoke(new())));
            return true;
        }

        var live = _entities.TryGetComponent<WGBioStatusComponent>(_bioBody, out var current) ? current : null;
        var state = live == null ? quote.Reserve : WGBioReserve.Read(live.State, _proto);
        var pending = profile.BioOrder.Count != 0;
        if (!_biological && !pending && WGBankedChemical.All.All(c => c.Balance(profile) == 0) && state.Stages.Count == 0)
            return false;

        _loadout.AddChild(_theme.Section(Loc.GetString("wg-bio-bank")));
        foreach (var chemical in Chemicals(profile, quote))
        {
            var left = chemical.Bank - chemical.Cost;
            var detail = chemical.Cost == 0 ? Loc.GetString("wg-bio-banked")
                : Loc.GetString("wg-bio-spending", ("cost", chemical.Cost), ("left", left));
            _loadout.AddChild(LoadoutEntry(_icons.Of(chemical.Icon), false, Loc.GetString(chemical.Name), detail,
                Loc.GetString("wg-bio-balance", ("bank", chemical.Bank), ("cap", WGBioOrder.BankCapacity)),
                left < 0 ? _theme.Bad : _theme.Good));
            if (chemical.Cost > WGBioOrder.BankCapacity)
                _loadout.AddChild(_theme.Wrapped(Loc.GetString("wg-bio-over-cap", ("cap", WGBioOrder.BankCapacity)), _theme.Bad));
            else if (left < 0)
                _loadout.AddChild(_theme.Wrapped(Loc.GetString("wg-bio-short", ("missing", -left)), _theme.Bad));
        }
        if (state.Stages.Count > 0)
        {
            _loadout.AddChild(new ProgressBar { MinValue = 0, MaxValue = WGBioReserve.Capacity, Value = state.Fuel, MinHeight = 8 });
            _loadout.AddChild(_theme.Wrapped(state.Status(_proto, live?.Rate), state.Fuel < WGBioReserve.Capacity / 5 ? _theme.Price : _theme.Good));
        }
        if (BioLocked)
            _loadout.AddChild(_theme.Wrapped(Loc.GetString("wg-bio-live"), _theme.Muted));

        foreach (var (id, stage) in state.Stages)
        {
            var mutation = _proto.Index<WGBioAugmentPrototype>(id);
            var row = new WGAugmentRowButton(_theme.Row, _theme.RowHover, _theme.RowHover, _theme.Row);
            row.AddChild(LoadoutEntry(_icons.Of(mutation.Icon), false, Loc.GetString(mutation.Name),
                Loc.GetString("wg-bio-dna"), Loc.GetString("wg-bio-stage", ("level", stage),
                    ("rate", mutation.Upkeep[stage - 1])), _theme.Good));
            row.OnPressed += _ => ShowBio(true);
            _loadout.AddChild(row);
        }
        if (pending)
            _loadout.AddChild(BioButton(Loc.GetString("wg-bio-cancel"), () => OnBioChanged?.Invoke(new())));
        return true;
    }

    /// <summary>All mutations are available together, independent of the body preview.</summary>
    private void AddBiological(HumanoidCharacterProfile profile)
    {
        var saved = WGBioReserve.Read(profile.BioAugments, _proto);
        var state = _liveState != null ? WGBioReserve.Read(_liveState, _proto) : BioQuote(profile)?.Reserve ?? saved;
        var reason = !WGBioOrder.Organic(profile, _proto) ? "wg-bio-needs-organic"
            : WGBioOrder.HasCyberware(profile, _proto) ? "wg-bio-remove-hardware" : null;
        _part.AddChild(_theme.Wrapped(Loc.GetString(reason ?? (BioLocked ? "wg-bio-locked" : "wg-bio-help")),
            reason == null ? _theme.Muted : _theme.Bad));
        bool? chimera = null;
        foreach (var mutation in _proto.EnumeratePrototypes<WGBioAugmentPrototype>().OrderBy(m => m.Chimera).ThenBy(m => m.ID))
        {
            if (chimera != mutation.Chimera)
            {
                chimera = mutation.Chimera;
                _part.AddChild(_theme.Section(Loc.GetString(mutation.Chimera ? "wg-chimera-group" : "wg-bio-xenonid-group")));
            }

            var id = mutation.ID;
            var stage = state.Stages.GetValueOrDefault(id);
            var original = saved.Stages.GetValueOrDefault(id);
            HumanoidCharacterProfile Change(int target)
            {
                var order = new Dictionary<string, int>(profile.BioOrder);
                if (target == original)
                    order.Remove(id);
                else
                    order[id] = target;
                return profile.WithBioOrder(order);
            }
            void Select(int target) => OnBioChanged?.Invoke(Change(target).BioOrder);

            var removing = stage == 0 && original > 0;
            var next = stage < 3 && !removing ? BioQuote(Change(stage + 1)) : null;
            var action = removing ? Loc.GetString("wg-bio-removing") : MutationPrice(mutation, stage);
            var info = new WGAugmentCardInfo(_icons.Of(mutation.Icon), Loc.GetString(mutation.Name),
                Loc.GetString(mutation.Description), action, string.Empty, _theme.Good);
            _part.AddChild(WGAugmentCard.Create(_theme, info, stage > 0, next == null || BioLocked, () => Select(stage + 1)));
            if (BioLocked)
                continue;
            if (stage != original)
                _part.AddChild(BioButton(Loc.GetString("wg-bio-undo"), () => Select(original)));
            else if (stage > 0)
                _part.AddChild(BioButton(Loc.GetString("wg-bio-remove"), () => Select(0)));
        }
    }

    /// <summary>Show the price of the next stage, including any one-time acquisition costs.</summary>
    private static string MutationPrice(WGBioAugmentPrototype mutation, int stage)
    {
        if (stage >= 3)
            return Loc.GetString("wg-bio-max");

        var key = (mutation.Chimera, stage) switch
        {
            (false, 0) => "wg-bio-install",
            (false, _) => "wg-bio-upgrade",
            (true, 0) => "wg-chimera-install",
            _ => "wg-chimera-upgrade",
        };
        return Loc.GetString(key, ("fee", mutation.Fee), (mutation.Chimera ? "ichor" : "goo", mutation.Costs[stage]),
            ("rate", mutation.Upkeep[stage]));
    }
}
