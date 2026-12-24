namespace Content.Shared.Humanoid;

public sealed partial class HumanoidAppearanceComponent
{
    /// <summary>The visor its player made (<see cref="Content.Shared._WG.RaceProtogen.Visor.WGVisorCode"/>), or empty. Only a body with a visor draws it.</summary>
    [DataField, AutoNetworkedField]
    public string Visor = string.Empty;
}
