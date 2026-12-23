namespace Xivglam;

public enum PlatePart
{
    Base,
    Top,
    Bottom,
    Backing,
    Pattern,
    PortraitFrame,
    PlateFrame,
    Accent,
}

public static class PlateParts
{
    public static readonly PlatePart[] All =
    [
        PlatePart.Base, PlatePart.Top, PlatePart.Bottom, PlatePart.Backing,
        PlatePart.Pattern, PlatePart.PortraitFrame, PlatePart.PlateFrame, PlatePart.Accent,
    ];

    public static string Label(this PlatePart part) => Loc.PartName(part);

    public static string EnglishLabel(this PlatePart part) => part switch
    {
        PlatePart.Base => "Base Plate",
        PlatePart.Top => "Top Border",
        PlatePart.Bottom => "Bottom Border",
        PlatePart.Backing => "Backing",
        PlatePart.Pattern => "Pattern Overlay",
        PlatePart.PortraitFrame => "Portrait Frame",
        PlatePart.PlateFrame => "Plate Frame",
        PlatePart.Accent => "Accent",
        _ => part.ToString(),
    };

    public static bool AllowsNone(this PlatePart part) => part != PlatePart.Base;

    public static byte DecorationSlot(this PlatePart part) => part switch
    {
        PlatePart.Backing => 1,
        PlatePart.Pattern => 2,
        PlatePart.PortraitFrame => 3,
        PlatePart.PlateFrame => 4,
        PlatePart.Accent => 5,
        _ => 0,
    };
}

public sealed class PlateDesign
{
    public string Name = string.Empty;
    public ushort Base;
    public byte Top;
    public byte Bottom;
    public ushort Backing;
    public ushort Pattern;
    public ushort PortraitFrame;
    public ushort PlateFrame;
    public ushort Accent;
    public bool PortraitLeft;

    public uint this[PlatePart part]
    {
        get => part switch
        {
            PlatePart.Base => Base,
            PlatePart.Top => Top,
            PlatePart.Bottom => Bottom,
            PlatePart.Backing => Backing,
            PlatePart.Pattern => Pattern,
            PlatePart.PortraitFrame => PortraitFrame,
            PlatePart.PlateFrame => PlateFrame,
            PlatePart.Accent => Accent,
            _ => 0,
        };
        set
        {
            switch (part)
            {
                case PlatePart.Base: Base = (ushort)value; break;
                case PlatePart.Top: Top = (byte)value; break;
                case PlatePart.Bottom: Bottom = (byte)value; break;
                case PlatePart.Backing: Backing = (ushort)value; break;
                case PlatePart.Pattern: Pattern = (ushort)value; break;
                case PlatePart.PortraitFrame: PortraitFrame = (ushort)value; break;
                case PlatePart.PlateFrame: PlateFrame = (ushort)value; break;
                case PlatePart.Accent: Accent = (ushort)value; break;
            }
        }
    }

    public PlateDesign Clone() => (PlateDesign)MemberwiseClone();

    public bool LooksLike(PlateDesign other)
    {
        foreach (var part in PlateParts.All)
            if (this[part] != other[part]) return false;
        return PortraitLeft == other.PortraitLeft;
    }
}
