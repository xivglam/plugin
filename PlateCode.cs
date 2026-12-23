using System;
using System.Linq;
using System.Text;

namespace Xivglam;

public static class PlateCode
{
    public const string Prefix = "a.";
    private const byte FirstVersion = 1;
    public const int MaxNameBytes = 60;
    private const int HeaderSize = 17;

    private static string? Find(string? text) => ShortCoder.Find(text, 'a', "PLATE");

    public static bool IsIn(string text) => Find(text) != null;

    public static string CleanName(string? name)
    {
        if (string.IsNullOrEmpty(name)) return string.Empty;
        var chars = name.ToCharArray();
        for (var i = 0; i < chars.Length; i++)
            if (chars[i] < 0x20) chars[i] = ' ';
        return new string(chars).Trim();
    }

    private static readonly ShortCoder.PartTable Table = new(ShortCodeTables.PlateLists.Select(ShortCoder.Ids).ToArray(), ShortCoder.Ids(ShortCodeTables.PlatePresets));

    private static PlateDesign Describe(ShortCoder io, PlateDesign d)
    {
        if (io.Pick([62, 2], 0) != 0) throw new FormatException();
        var left = io.Flag(1, 4, d.PortraitLeft);
        var parts = io.Parts(Table, [d.Base, d.Top, d.Bottom, d.Backing, d.Pattern, d.PortraitFrame, d.PlateFrame, d.Accent]);
        var name = CleanName(d.Name);
        name = io.Flag(1, 2, name.Length > 0) ? io.Name(MaxNameBytes, name) : string.Empty;
        return new PlateDesign
        {
            Name = CleanName(name),
            PortraitLeft = left,
            Base = (ushort)parts[0],
            Top = (byte)Math.Min(parts[1], byte.MaxValue),
            Bottom = (byte)Math.Min(parts[2], byte.MaxValue),
            Backing = (ushort)parts[3],
            Pattern = (ushort)parts[4],
            PortraitFrame = (ushort)parts[5],
            PlateFrame = (ushort)parts[6],
            Accent = (ushort)parts[7],
        };
    }

    public static string Encode(PlateDesign design) => Prefix + ShortCoder.Write(io => Describe(io, design));

    public static bool TryDecode(string? text, out PlateDesign design, out string error)
    {
        design = new PlateDesign();
        var code = Find(text);
        if (code == null)
        {
            error = Loc.T("No plate code found. A code starts with \"a.\"");
            return false;
        }

        if (ShortCoder.IsShort(code))
        {
            try
            {
                design = ShortCoder.Read(code, io => Describe(io, new PlateDesign()));
                error = string.Empty;
                return true;
            }
            catch (FormatException)
            {
                error = Loc.T("This plate code is incomplete. Copy the whole code and try again.");
                return false;
            }
        }

        byte[] bytes;
        try
        {
            var b64 = code.Replace('-', '+').Replace('_', '/');
            b64 = b64.PadRight(b64.Length + (4 - b64.Length % 4) % 4, '=');
            bytes = Convert.FromBase64String(b64);
        }
        catch (FormatException)
        {
            error = Loc.T("This plate code is damaged (it is not valid base64).");
            return false;
        }

        var incomplete = Loc.T("This plate code is incomplete. Copy the whole code and try again.");
        if (bytes.Length < HeaderSize + 1)
        {
            error = incomplete;
            return false;
        }

        if (bytes[0] != FirstVersion)
        {
            error = Loc.T("This plate code uses format version {0}, which this version of the plugin does not understand.", bytes[0]);
            return false;
        }

        int nameLength = bytes[16];
        if (nameLength > MaxNameBytes || bytes.Length != HeaderSize + nameLength + 1)
        {
            error = incomplete;
            return false;
        }

        if (Crc8(bytes, bytes.Length - 1) != bytes[^1])
        {
            error = Loc.T("This plate code is damaged (the checksum does not match). Copy it again.");
            return false;
        }

        design = new PlateDesign
        {
            Name = CleanName(Encoding.UTF8.GetString(bytes, HeaderSize, nameLength)),
            PortraitLeft = (bytes[1] & 1) != 0,
            Base = ReadU16(bytes, 2),
            Top = bytes[4],
            Bottom = bytes[5],
            Backing = ReadU16(bytes, 6),
            Pattern = ReadU16(bytes, 8),
            PortraitFrame = ReadU16(bytes, 10),
            PlateFrame = ReadU16(bytes, 12),
            Accent = ReadU16(bytes, 14),
        };
        error = string.Empty;
        return true;
    }

    private static ushort ReadU16(byte[] bytes, int offset) => (ushort)(bytes[offset] | (bytes[offset + 1] << 8));

    private static byte Crc8(byte[] bytes, int length)
    {
        byte crc = 0;
        for (var i = 0; i < length; i++)
        {
            crc ^= bytes[i];
            for (var bit = 0; bit < 8; bit++)
                crc = (byte)((crc & 0x80) != 0 ? (crc << 1) ^ 0x07 : crc << 1);
        }

        return crc;
    }
}
