namespace Xivglam;

internal static class Website
{
    public const string Address = "https://xivglam.com";

    public static string PlateLink(string code) => $"{Address}/plate/{code}";

    public static string PortraitLink(PortraitCodes.Preset preset) => $"{Address}/portrait/{PortraitCodes.EncodePortrait(preset)}";
}
