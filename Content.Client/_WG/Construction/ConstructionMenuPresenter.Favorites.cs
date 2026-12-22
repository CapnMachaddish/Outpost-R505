using System.Linq;
using Content.Shared._WG.Construction;
using Content.Shared.Construction.Prototypes;
using Robust.Shared.Configuration;

namespace Content.Client.Construction.UI;

internal sealed partial class ConstructionMenuPresenter
{
    [Dependency] private IConfigurationManager _wgCfg = default!;

    /// <summary>Takes up the favorites of earlier sessions. Recipes that are gone since are left out.</summary>
    private void WgLoadFavorites()
    {
        _favoritedRecipes.Clear();
        foreach (var id in _wgCfg.GetCVar(WGConstructionCVars.Favorites).Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            if (_prototypeManager.TryIndex<ConstructionPrototype>(id, out var recipe) && !_favoritedRecipes.Contains(recipe))
                _favoritedRecipes.Add(recipe);
        }
    }

    /// <summary>Keeps the favorites for the next session.</summary>
    private void WgSaveFavorites()
    {
        _wgCfg.SetCVar(WGConstructionCVars.Favorites, string.Join(',', _favoritedRecipes.Select(recipe => recipe.ID)));
        _wgCfg.SaveToFile();
    }
}
