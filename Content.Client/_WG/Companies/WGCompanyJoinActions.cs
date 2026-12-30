using System.Linq;
using Content.Shared._WG.Companies;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Utility;

namespace Content.Client._WG.Companies;

/// <summary>The join buttons for a company, shared by the Companies list and a company's profile.</summary>
public static class WGCompanyJoinActions
{
    /// <summary>Apply, cancel or join buttons for a company the character isn't in, or a note when they can't use them.</summary>
    /// <param name="explain">Says why the character can't join; the Companies list says it once, above its entries.</param>
    public static Control? Build(WGCompanyClientSystem system, WGCompanyState? state, WGCompanyListing company, bool explain = true)
    {
        if (state == null)
            return null;
        if (state.Characters.Count(character => character.CompanyId == company.Id) >= WGCompanyPolicy.MaximumCharactersPerPlayer)
            return new Label { Text = Loc.GetString("wg-company-same-player", ("max", WGCompanyPolicy.MaximumCharactersPerPlayer)), FontColorOverride = Color.FromHex("#C8C8C8") };
        if (state.CharacterName is not { } name)
            return null;
        if (state.Own is { } own)
        {
            return explain && own.Id != company.Id
                ? Note(Loc.GetString("wg-company-join-has-company", ("name", name), ("tag", own.Tag), ("company", own.Name)))
                : null;
        }

        // Without a company of its own, only the Ironman trait keeps a character out.
        var barred = state.CanJoin ? null : Loc.GetString("wg-company-join-ironman", ("name", name));
        var actions = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 6, HorizontalExpand = true };
        if (company.Ranks?.FirstOrDefault(rank => rank.Id == company.OpenRankId) is { } openRank)
        {
            var join = new Button { Text = Loc.GetString("wg-company-join-open", ("rank", openRank.Title)), Disabled = barred != null, ToolTip = barred, StyleClasses = { "ButtonAccept" } };
            join.OnPressed += _ => system.Send(new WGCompanyRequest(WGCompanyAction.JoinOpen) { CompanyId = company.Id });
            actions.AddChild(join);
        }
        if (state.Applications.Contains(company.Id))
        {
            var cancel = new Button { Text = Loc.GetString("wg-company-apply-cancel") };
            cancel.OnPressed += _ => system.Send(new WGCompanyRequest(WGCompanyAction.CancelApplication) { CompanyId = company.Id });
            actions.AddChild(cancel);
        }
        else
        {
            var apply = new Button { Text = Loc.GetString("wg-company-apply"), Disabled = barred != null, ToolTip = barred };
            apply.OnPressed += _ => new WGCompanyApplyWindow(company, system.Send).OpenCentered();
            actions.AddChild(apply);
        }

        if (barred == null || !explain)
            return actions;

        return new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 4, HorizontalExpand = true,
            Children = { actions, Note(barred) },
        };
    }

    private static RichTextLabel Note(string text)
    {
        var label = new RichTextLabel { HorizontalExpand = true };
        label.SetMessage(FormattedMessage.FromUnformatted(text));
        return label;
    }
}
