using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Xivglam;

public static class PortraitCodes
{
    public const int PresetMagic = 1397773384;
    public const ushort PresetVersion = 1;
    public const int PresetSize = 58;

    public const string PortraitPrefix = "p.";

    public sealed class Preset
    {
        public Half[] CameraPosition = new Half[4];
        public Half[] CameraTarget = new Half[4];
        public short ImageRotation;
        public byte CameraZoom;
        public ushort BannerTimeline;
        public float AnimationProgress;
        public byte Expression;
        public Half[] HeadDirection = new Half[2];
        public Half[] EyeDirection = new Half[2];
        public byte DirectionalLightingColorRed;
        public byte DirectionalLightingColorGreen;
        public byte DirectionalLightingColorBlue;
        public byte DirectionalLightingBrightness;
        public short DirectionalLightingVerticalAngle;
        public short DirectionalLightingHorizontalAngle;
        public byte AmbientLightingColorRed;
        public byte AmbientLightingColorGreen;
        public byte AmbientLightingColorBlue;
        public byte AmbientLightingBrightness;
        public ushort BannerBg;
        public ushort BannerFrame;
        public ushort BannerDecoration;

        public bool LooksLike(Preset other)
        {
            static bool Near(Half[] a, Half[] b)
            {
                for (var i = 0; i < Math.Min(a.Length, 3); i++)
                    if (!(Math.Abs((float)a[i] - (float)b[i]) <= 0.004f) && !a[i].Equals(b[i])) return false;
                return true;
            }

            return Near(CameraPosition, other.CameraPosition) && Near(CameraTarget, other.CameraTarget)
                && Near(HeadDirection, other.HeadDirection) && Near(EyeDirection, other.EyeDirection)
                && Math.Abs(AnimationProgress - other.AnimationProgress) <= 0.05f
                && (ImageRotation, CameraZoom, BannerTimeline, Expression) == (other.ImageRotation, other.CameraZoom, other.BannerTimeline, other.Expression)
                && (DirectionalLightingColorRed, DirectionalLightingColorGreen, DirectionalLightingColorBlue, DirectionalLightingBrightness)
                    == (other.DirectionalLightingColorRed, other.DirectionalLightingColorGreen, other.DirectionalLightingColorBlue, other.DirectionalLightingBrightness)
                && (DirectionalLightingVerticalAngle, DirectionalLightingHorizontalAngle) == (other.DirectionalLightingVerticalAngle, other.DirectionalLightingHorizontalAngle)
                && (AmbientLightingColorRed, AmbientLightingColorGreen, AmbientLightingColorBlue, AmbientLightingBrightness)
                    == (other.AmbientLightingColorRed, other.AmbientLightingColorGreen, other.AmbientLightingColorBlue, other.AmbientLightingBrightness)
                && (BannerBg, BannerFrame, BannerDecoration) == (other.BannerBg, other.BannerFrame, other.BannerDecoration);
        }
    }

    public static string EncodePreset(Preset preset)
    {
        using var stream = new MemoryStream(PresetSize);
        using var writer = new BinaryWriter(stream);
        writer.Write(PresetMagic);
        writer.Write(PresetVersion);
        WriteHalves(writer, preset.CameraPosition, 4);
        WriteHalves(writer, preset.CameraTarget, 4);
        writer.Write(preset.ImageRotation);
        writer.Write(preset.CameraZoom);
        writer.Write(preset.BannerTimeline);
        writer.Write(preset.AnimationProgress);
        writer.Write(preset.Expression);
        WriteHalves(writer, preset.HeadDirection, 2);
        WriteHalves(writer, preset.EyeDirection, 2);
        writer.Write(preset.DirectionalLightingColorRed);
        writer.Write(preset.DirectionalLightingColorGreen);
        writer.Write(preset.DirectionalLightingColorBlue);
        writer.Write(preset.DirectionalLightingBrightness);
        writer.Write(preset.DirectionalLightingVerticalAngle);
        writer.Write(preset.DirectionalLightingHorizontalAngle);
        writer.Write(preset.AmbientLightingColorRed);
        writer.Write(preset.AmbientLightingColorGreen);
        writer.Write(preset.AmbientLightingColorBlue);
        writer.Write(preset.AmbientLightingBrightness);
        writer.Write(preset.BannerBg);
        writer.Write(preset.BannerFrame);
        writer.Write(preset.BannerDecoration);
        writer.Flush();
        return Convert.ToBase64String(stream.ToArray());
    }

    private static readonly int[] Around = [1, 1, 1, 1, 1, 1, 4, 8, 16, 30, 50, 80, 130, 200, 200, 60, 8, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 100];
    private static readonly int[] Ahead = [1, 1, 1, 1, 1, 1, 1, 1, 1, 2, 4, 10, 30, 90, 300, 300, 20, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 4];
    private static readonly Half[] UsualTarget = [Half.Zero, (Half)(-0.12), Half.Zero, Half.One];
    private static readonly Half[] UsualPosition = [Half.Zero, (Half)(-0.05), (Half)1.1, Half.One];
    private static readonly int[] JobChances = Enumerable.Range(0, 64).Select(id => id == 0 ? 8 : id < 8 || id is 26 or 29 ? 2 : id < 19 ? 3 : id < 44 ? 8 : 2).ToArray();
    private static readonly int[] ExpressionChances = Enumerable.Range(0, 48).Select(id => id == 0 ? 40 : id < 30 ? 6 : 1).ToArray();
    private static readonly ShortCoder.PartTable Parts = new(ShortCodeTables.PortraitLists.Select(n => Enumerable.Range(1, n).ToArray()).ToArray(), ShortCoder.Ids(ShortCodeTables.PortraitPresets));
    private static readonly ShortCoder.PartTable Poses = new([ShortCoder.Ids(ShortCodeTables.PortraitPoses)], []);

    private static bool Same(Half[] a, Half[] b) => a.Select(BitConverter.HalfToUInt16Bits).SequenceEqual(b.Select(BitConverter.HalfToUInt16Bits));

    private static Half HalfNumber(ShortCoder io, int[] chances, int minus, Half value)
    {
        var h = BitConverter.HalfToUInt16Bits(value);
        var power = io.Pick(chances, h == 0 ? 32 : (h >> 10) & 31);
        if (power == 32) return Half.Zero;
        var sign = io.Flag(minus, 8, h >> 15 == 1);
        return BitConverter.UInt16BitsToHalf((ushort)((sign ? 0x8000 : 0) | (power << 10) | io.Number(1024, h & 1023)));
    }

    private static Half[] Point(ShortCoder io, Half[] usual, int[] minus, bool ahead, Half[] value)
    {
        if (io.Flag(1, 4, Same(value, usual))) return usual.ToArray();
        var result = new Half[4];
        for (var i = 0; i < 3; i++) result[i] = HalfNumber(io, ahead && i == 2 ? Ahead : Around, minus[i], value[i]);
        result[3] = io.Flag(255, 256, value[3] == Half.One) ? Half.One : BitConverter.UInt16BitsToHalf((ushort)io.Number(65536, BitConverter.HalfToUInt16Bits(value[3])));
        return result;
    }

    private static Half[] Direction(ShortCoder io, Half[] value)
    {
        var hundredths = value.Select(v => Half.IsFinite(v) ? (int)Math.Round((double)v * 100, MidpointRounding.AwayFromZero) : 1000).ToArray();
        var kind = Same(value, [Half.Zero, Half.Zero]) ? 0
            : hundredths.All(v => Math.Abs(v) <= 100) && Same(value, hundredths.Select(v => (Half)(v / 100.0)).ToArray()) ? 1 : 2;
        kind = io.Pick([8, 4, 4], kind);
        var result = new Half[2];
        for (var i = 0; i < 2; i++)
            result[i] = kind == 0 ? Half.Zero : kind == 1 ? (Half)((io.Number(201, hundredths[i] + 100) - 100) / 100.0) : HalfNumber(io, Around, 4, value[i]);
        return result;
    }

    private static float FrameNumber(ShortCoder io, float value)
    {
        var tenths = value > 0 && value < 104858 ? (int)Math.Round((double)value * 10, MidpointRounding.AwayFromZero) : -1;
        var kind = value == 0 ? 0 : tenths < 0 || tenths >= 1048576 || (float)(tenths / 10.0) != value ? 3 : tenths < 4096 ? 1 : 2;
        kind = io.Pick([3, 10, 1, 4], kind);
        if (kind == 0) return 0;
        if (kind < 3) return (float)(io.Number(kind == 1 ? 4096 : 1048576, tenths) / 10.0);
        var bits = BitConverter.SingleToUInt32Bits(value);
        var power = (int)(bits >> 23);
        power = io.Flag(15, 16, power is >= 126 and < 138) ? 126 + io.Number(12, power - 126) : io.Number(512, power);
        return BitConverter.UInt32BitsToSingle((uint)power << 23 | (uint)io.Number(8388608, (int)(bits & 8388607)));
    }

    private static (byte R, byte G, byte B) Colour(ShortCoder io, byte usual, byte r, byte g, byte b)
        => io.Flag(5, 8, r == usual && g == usual && b == usual) ? (usual, usual, usual) : ((byte)io.Number(256, r), (byte)io.Number(256, g), (byte)io.Number(256, b));

    private static int Mostly(ShortCoder io, int usual, int yes, int min, int max, int value) => io.Flag(yes, 16, value == usual) ? usual : io.Within(min, max, value);

    private static (Preset Preset, int Job) DescribePortrait(ShortCoder io, Preset s, int job)
    {
        if (io.Pick([62, 2], 0) != 0) throw new FormatException();
        job = io.Flag(255, 256, job < 64) ? io.Pick(JobChances, job) : io.Number(65536, job);
        var o = new Preset
        {
            BannerTimeline = (ushort)io.Parts(Poses, [s.BannerTimeline])[0],
            AnimationProgress = FrameNumber(io, s.AnimationProgress),
            Expression = (byte)(io.Flag(255, 256, s.Expression < 48) ? io.Pick(ExpressionChances, s.Expression) : io.Number(256, s.Expression)),
            HeadDirection = Direction(io, s.HeadDirection),
            EyeDirection = Direction(io, s.EyeDirection),
            CameraTarget = Point(io, UsualTarget, [4, 6, 4], false, s.CameraTarget),
            CameraPosition = Point(io, UsualPosition, [4, 4, 1], true, s.CameraPosition),
            CameraZoom = (byte)Mostly(io, 100, 4, 0, 200, s.CameraZoom),
            ImageRotation = (short)Mostly(io, 0, 12, -90, 90, s.ImageRotation),
        };
        (o.DirectionalLightingColorRed, o.DirectionalLightingColorGreen, o.DirectionalLightingColorBlue) =
            Colour(io, 255, s.DirectionalLightingColorRed, s.DirectionalLightingColorGreen, s.DirectionalLightingColorBlue);
        o.DirectionalLightingBrightness = (byte)Mostly(io, 127, 6, 0, 255, s.DirectionalLightingBrightness);
        o.DirectionalLightingVerticalAngle = (short)Mostly(io, 133, 7, -180, 180, s.DirectionalLightingVerticalAngle);
        o.DirectionalLightingHorizontalAngle = (short)Mostly(io, -77, 7, -180, 180, s.DirectionalLightingHorizontalAngle);
        (o.AmbientLightingColorRed, o.AmbientLightingColorGreen, o.AmbientLightingColorBlue) =
            Colour(io, 51, s.AmbientLightingColorRed, s.AmbientLightingColorGreen, s.AmbientLightingColorBlue);
        o.AmbientLightingBrightness = (byte)Mostly(io, 127, 6, 0, 255, s.AmbientLightingBrightness);
        var parts = io.Parts(Parts, [s.BannerBg, s.BannerFrame, s.BannerDecoration]);
        (o.BannerBg, o.BannerFrame, o.BannerDecoration) = ((ushort)parts[0], (ushort)parts[1], (ushort)parts[2]);
        return (o, job);
    }

    public static string EncodePortrait(Preset preset, int job = 0) => PortraitPrefix + ShortCoder.Write(io => DescribePortrait(io, preset, job));

    public static bool TryDecodePreset(string? text, out Preset preset, out string error)
    {
        preset = new Preset();
        if (ShortCoder.Find(text, 'p', "PORT") is { } code)
        {
            try
            {
                preset = ShortCoder.Read(code, io => DescribePortrait(io, new Preset(), 0)).Preset;
                error = string.Empty;
                return true;
            }
            catch (FormatException)
            {
                error = Loc.T("This portrait preset is incomplete.");
                return false;
            }
        }

        byte[] bytes;
        try
        {
            bytes = Convert.FromBase64String((text ?? string.Empty).Trim());
        }
        catch (FormatException)
        {
            error = Loc.T("This is not a portrait preset code.");
            return false;
        }

        if (bytes.Length < 8 || BitConverter.ToInt32(bytes, 0) != PresetMagic)
        {
            error = Loc.T("This is not a portrait preset code.");
            return false;
        }

        var version = BitConverter.ToUInt16(bytes, 4);
        if (version != PresetVersion || bytes.Length < PresetSize)
        {
            error = version != PresetVersion ? Loc.T("This portrait preset uses format version {0}, which is not supported.", version) : Loc.T("This portrait preset is incomplete.");
            return false;
        }

        using var reader = new BinaryReader(new MemoryStream(bytes, 6, bytes.Length - 6));
        ReadHalves(reader, preset.CameraPosition);
        ReadHalves(reader, preset.CameraTarget);
        preset.ImageRotation = reader.ReadInt16();
        preset.CameraZoom = reader.ReadByte();
        preset.BannerTimeline = reader.ReadUInt16();
        preset.AnimationProgress = reader.ReadSingle();
        preset.Expression = reader.ReadByte();
        ReadHalves(reader, preset.HeadDirection);
        ReadHalves(reader, preset.EyeDirection);
        preset.DirectionalLightingColorRed = reader.ReadByte();
        preset.DirectionalLightingColorGreen = reader.ReadByte();
        preset.DirectionalLightingColorBlue = reader.ReadByte();
        preset.DirectionalLightingBrightness = reader.ReadByte();
        preset.DirectionalLightingVerticalAngle = reader.ReadInt16();
        preset.DirectionalLightingHorizontalAngle = reader.ReadInt16();
        preset.AmbientLightingColorRed = reader.ReadByte();
        preset.AmbientLightingColorGreen = reader.ReadByte();
        preset.AmbientLightingColorBlue = reader.ReadByte();
        preset.AmbientLightingBrightness = reader.ReadByte();
        preset.BannerBg = reader.ReadUInt16();
        preset.BannerFrame = reader.ReadUInt16();
        preset.BannerDecoration = reader.ReadUInt16();
        error = string.Empty;
        return true;
    }

    private static void WriteHalves(BinaryWriter writer, Half[] values, int count)
    {
        for (var i = 0; i < count; i++) writer.Write(i < values.Length ? values[i] : Half.Zero);
    }

    private static void ReadHalves(BinaryReader reader, Half[] values)
    {
        for (var i = 0; i < values.Length; i++) values[i] = reader.ReadHalf();
    }
}
