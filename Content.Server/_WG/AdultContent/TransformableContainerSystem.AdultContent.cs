using Content.Server.Chemistry.Components;
using Content.Shared._WG.AdultContent;

namespace Content.Server.Chemistry.EntitySystems;

public sealed partial class TransformableContainerSystem
{
    /// <summary>
    /// The server names a glass after its drink, which for an adult drink is the plain name. This adds the real one, for the
    /// players who may read it, and removes it once the glass holds anything else.
    /// </summary>
    private void WgUpdateAdultLook(Entity<TransformableContainerComponent> ent)
    {
        if (ent.Comp.CurrentReagent is { WgAdult: { } text } drink)
        {
            var content = EnsureComp<WGAdultContentComponent>(ent);
            // As OnRefreshNameModifiers names it: on the server the drink's name is the plain one.
            content.Look = new WGAdultLook
            {
                Text = text,
                Glass = Loc.GetString("transformable-container-component-glass", ("reagent", drink.LocalizedName)),
            };
            content.Toggle = drink.WgAdultToggle;
            Dirty(ent, content);
        }
        else if (TryComp<WGAdultContentComponent>(ent, out var old) && old.Look is { Glass: not null })
        {
            RemComp<WGAdultContentComponent>(ent);
        }
    }
}
