using System.Threading.Tasks;
using Content.Shared._Shitmed.Cybernetics;
using Content.Shared._WG.Augments;
using Content.Shared._WG.BioAugments;
using Content.Shared.Body.Components;
using Content.Shared.Body.Organ;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Robust.Shared.Containers;
using Content.Shared.Mobs.Components;
using Content.Shared.Preferences;
using Robust.Shared.Enums;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Content.Server._WG.BioAugments;

namespace Content.Server._WG.Augments;

public sealed partial class WGAugmentSystem
{
    private WGBioAugmentSystem Bio => EntityManager.System<WGBioAugmentSystem>();

    private void InitializeBioGrafts()
    {
        _players.PlayerStatusChanged += OnBioSessionChanged;
        SubscribeLocalEvent<BodyPartComponent, ContainerIsInsertingAttemptEvent>(OnBioGraft);
        SubscribeLocalEvent<WGBioStatusComponent, ContainerIsInsertingAttemptEvent>(OnBioRoot);
    }

    public override void Shutdown()
    {
        _players.PlayerStatusChanged -= OnBioSessionChanged;
        base.Shutdown();
    }

    private void OnBioSessionChanged(object? sender, SessionStatusEventArgs args)
    {
        if (args.NewStatus == SessionStatus.InGame)
            SendBioDeployment(args.Session.UserId);
    }

    /// <summary>Use the same association for the editor and server settlement, including cryo and reconnects.</summary>
    private void SendBioDeployment(NetUserId user)
    {
        if (!_players.TryGetSessionById(user, out var session) || session.Status != SessionStatus.InGame)
            return;

        var played = _played.GetValueOrDefault(user) ?? _asleep.GetValueOrDefault(user);
        NetEntity? body = played != null && !TerminatingOrDeleted(played.Body) ? GetNetEntity(played.Body) : null;
        RaiseNetworkEvent(new WGBioDeploymentEvent(played?.Slot, body), session);
    }

    private void OnBioRoot(Entity<WGBioStatusComponent> ent, ref ContainerIsInsertingAttemptEvent args)
    {
        if (args.Container.ID == SharedBodySystem.BodyRootContainerId && HasHardware(args.EntityUid))
            args.Cancel();
    }

    private void OnBioGraft(Entity<BodyPartComponent> parent, ref ContainerIsInsertingAttemptEvent args)
    {
        if (parent.Comp.Body is not { } body || !HasComp<WGBioStatusComponent>(body))
            return;

        var slot = args.Container.ID;
        if ((slot.StartsWith(SharedBodySystem.PartSlotContainerIdPrefix, StringComparison.Ordinal)
             || slot.StartsWith(SharedBodySystem.OrganSlotContainerIdPrefix, StringComparison.Ordinal))
            && HasHardware(args.EntityUid))
            args.Cancel();
    }

    /// <summary>Check the entire graft, including upgraded organic organs inside a donor limb.</summary>
    private bool HasHardware(EntityUid graft)
    {
        if (!TryComp<BodyPartComponent>(graft, out var part))
            return HasComp<OrganComponent>(graft) && IsHardware(graft);

        foreach (var (child, component) in _body.GetBodyPartChildren(graft, part))
        {
            if (IsHardware(child))
                return true;
            foreach (var (organ, _) in _body.GetPartOrgans(child, component))
            {
                if (IsHardware(organ))
                    return true;
            }
        }
        return false;
    }

    private bool IsHardware(EntityUid uid)
    {
        if (HasComp<CyberneticsComponent>(uid))
            return true;

        var id = Prototype(uid);
        foreach (var augment in _proto.EnumeratePrototypes<WGAugmentPrototype>())
        {
            if (id != null && (augment.Part?.Id == id || augment.Organ?.Id == id))
                return true;
            if (augment.Kind == WGAugmentKind.Upgrade && Surgeon(augment) is { } surgeon
                && (surgeon.TargetOrgan != null
                    ? CompOrNull<OrganComponent>(uid)?.SlotId == surgeon.TargetOrgan
                    : CompOrNull<BodyPartComponent>(uid)?.PartType == surgeon.TargetBodyPart)
                && _autoSurgeon.WgHasUpgrade(uid, surgeon))
                return true;
        }
        return false;
    }

    /// <summary>Report installed DNA to a scanner without disclosing the owner's fuel or pulse readings.</summary>
    public Dictionary<string, int>? ReadMutations(EntityUid body) =>
        TryComp<WGBioHostComponent>(body, out var host) ? new(host.Reserve.Stages) : null;

    /// <summary>Offer only deployed characters whose players still control their original living bodies.</summary>
    internal IEnumerable<(string Name, string Account, EntityUid Body)> DeployedBioCharacters()
    {
        foreach (var (user, played) in _played)
        {
            var body = played.Body;
            if (!_players.TryGetSessionById(user, out var session) || session.Status != SessionStatus.InGame
                || session.AttachedEntity != body || TerminatingOrDeleted(body)
                || !HasComp<BodyComponent>(body) || !HasComp<MobStateComponent>(body)
                || _mobState.IsDead(body) || CompOrNull<WGBioHostComponent>(body) is { Sleeping: true })
                continue;

            yield return (MetaData(body).EntityName, session.Name, body);
        }
    }

    /// <summary>Only the connected owner in the original body can change this character slot.</summary>
    internal sealed record BioAccount(ICommonSession Session, int Slot, HumanoidCharacterProfile Profile);

    internal BioAccount? FindBioAccount(EntityUid body)
    {
        if (!_players.TryGetSessionByEntity(body, out var session)
            || !_played.TryGetValue(session.UserId, out var played) || played.Body != body
            || !_preferences.TryGetCachedPreferences(session.UserId, out var prefs)
            || prefs.Characters.GetValueOrDefault(played.Slot) is not HumanoidCharacterProfile profile)
            return null;

        return new BioAccount(session, played.Slot, profile);
    }

    /// <summary>Reject grafted cyberware as well as saved hardware and trait prosthetics.</summary>
    internal bool CanGrantBio(EntityUid body, BioAccount? account) =>
        (account == null || WGBioOrder.Organic(account.Profile, _proto) && !WGBioOrder.HasCyberware(account.Profile, _proto))
        && _body.GetRootPartOrNull(body) is { } root && !HasHardware(root.Entity);

    /// <summary>Saves DNA, a black goo balance or both to a character, and leaves the rest of it as it is by then.</summary>
    /// <param name="state">The DNA, or null to keep it.</param>
    /// <param name="bank">The balance staff set, or null to keep it.</param>
    internal Task SaveBio(BioAccount account, string? state, int? bank = null) =>
        Save(account.Session.UserId, account.Slot, latest => latest.WithBioAugments(state ?? latest.BioAugments, bank));

    /// <summary>Keep the database result separate from the subsequent display update.</summary>
    internal Task<bool> ChangeChemicalBalance(BioAccount account, WGBankedChemical chemical, int delta) =>
        _preferences.TryChangeChemicalBalance(account.Session.UserId, account.Slot, account.Profile, chemical, delta);

    internal void RefreshChemicals(BioAccount account) => _preferences.ResendPreferences(account.Session.UserId);

    /// <summary>Reject mixed orders before any hardware can be sold, installed or paid for.</summary>
    internal bool TrySettleBio(NetUserId user, int slot, ref HumanoidCharacterProfile sent,
        HumanoidCharacterProfile? stored)
    {
        var state = stored?.BioAugments ?? "";
        var bank = stored?.BankedGoo ?? 0;
        var ichor = stored?.BankedIchor ?? 0;
        var pending = sent.BioOrder.Count > 0;
        if (state.Length == 0 && !pending)
        {
            sent = sent.WithBioAugments("", bank, ichor);
            return true;
        }

        if (stored == null || sent.BioAugments != state || !WGBankedChemical.SameBalances(sent, stored)
            || WGBioOrder.HasCyberware(sent, _proto) || stored.AugmentUnlocks.Count > 0
            || pending && (_played.GetValueOrDefault(user)?.Slot == slot || _asleep.GetValueOrDefault(user)?.Slot == slot))
            return false;

        var order = WGBioOrder.Quote(sent, _proto);
        if (order == null || !order.CoversChemicals(stored) || order.Credits > sent.BankBalance)
            return false;

        sent = sent.WithBioAugments(order.Reserve.PackDna(), bank - order.GooCost,
                ichor - order.IchorCost)
            .WithBankBalance(sent.BankBalance - order.Credits);
        return true;
    }
}
