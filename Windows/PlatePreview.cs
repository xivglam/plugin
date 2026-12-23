using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Textures.TextureWraps;
using Lumina.Excel.Sheets;

namespace Xivglam.Windows;

internal static class PlatePreview
{
    private const float ViewX = -130, ViewY = -110, ViewW = 1000, ViewH = 640;

    private const float AxisLine = 17f / 12f, TrumpLine = 30f / 23f, JupiterLine = 35f / 23f, MiedingerLine = 18f / 14f;

    private static readonly byte[] JobIconCell =
    [
        0, 1, 2, 3, 4, 5, 6, 29, 30, 31, 32, 33, 34, 35, 36, 37, 38, 39, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18,
        19, 20, 21, 22, 23, 24, 25, 26, 27, 28, 40, 41, 42,
    ];

    private static uint[]? textColours;
    private static uint[]? titleColours;
    private static uint worldEdgeColour;

    private enum Across
    {
        Left,
        Centre,
        Right,
    }

    private enum Down
    {
        Top,
        Middle,
        Bottom,
    }

    public static void Draw(PlateDesign design, Catalog catalog, float width, PlateContents? contents, PlatePortrait portrait, GameFonts fonts)
    {
        var scale = width / ViewW;
        var size = new Vector2(width, ViewH * scale);
        var origin = ImGui.GetCursorScreenPos();
        ImGui.Dummy(size);

        var draw = ImGui.GetWindowDrawList();
        Theme.Checkerboard(draw, origin, origin + size);
        draw.PushClipRect(origin, origin + size, true);

        Vector2 At(float x, float y) => origin + new Vector2((x - ViewX) * scale, (y - ViewY) * scale);

        void Layer(PlatePart part, float x, float y, float w, float h)
        {
            var item = catalog.Find(part, design[part]);
            if (item == null || item.Icon == 0) return;
            if (part == PlatePart.Accent && item.Subtype == 1)
            {
                x += w * 0.125f;
                y += h * 0.125f;
                w *= 0.75f;
                h *= 0.75f;
            }

            draw.AddImage(Icon(item.Icon).Handle, At(x, y), At(x + w, y + h));
        }

        var left = design.PortraitLeft;
        Layer(PlatePart.Backing, -270, -150, 1280, 720);
        if (catalog.Find(PlatePart.Base, design.Base) == null)
            draw.AddRectFilled(At(0, 0), At(740, 420), Theme.U32(Theme.Surface));
        Layer(PlatePart.Base, 0, 0, 740, 420);
        Layer(PlatePart.Pattern, 0, 0, 740, 420);
        DrawPortrait(draw, At(left ? 32f : 452f, 0), At((left ? 32f : 452f) + 256, 420), portrait);
        Layer(PlatePart.PlateFrame, -110, -64, 960, 520);
        Layer(PlatePart.PortraitFrame, left ? -60 : 360, -150, 440, 720);
        Layer(PlatePart.Bottom, -110, 328, 960, 128);
        Layer(PlatePart.Top, -110, -64, 960, 128);
        Layer(PlatePart.Accent, left ? -96 : 580, 230, 256, 256);

        if (contents != null)
            DrawContents(draw, origin, scale, design, catalog, contents, fonts);

        draw.PopClipRect();
        Theme.Frame(draw, origin, origin + size, Theme.Line, Theme.PanelRadius);
    }

    public static IDalamudTextureWrap Icon(uint icon)
        => Plugin.TextureProvider.GetFromGameIcon(new GameIconLookup(icon, false, false)).GetWrapOrEmpty();

    private static void DrawPortrait(ImDrawListPtr draw, Vector2 min, Vector2 max, PlatePortrait portrait)
    {
        var top = ImGui.GetColorU32(new Vector4(0.34f, 0.38f, 0.48f, 0.85f));
        var bottom = ImGui.GetColorU32(new Vector4(0.14f, 0.15f, 0.20f, 0.85f));
        draw.AddRectFilledMultiColor(min, max, top, top, bottom, bottom);
        if (portrait.Texture == 0)
        {
            var label = Loc.T("Portrait");
            draw.AddText((min + max) / 2 - ImGui.CalcTextSize(label) / 2, ImGui.GetColorU32(new Vector4(1f, 1f, 1f, 0.55f)), label);
            return;
        }

        draw.AddImage(new ImTextureID(portrait.Texture), min, max);
        if (portrait.FrameIcon != 0) draw.AddImage(Icon(portrait.FrameIcon).Handle, min, max);
        if (portrait.DecorationIcon != 0) draw.AddImage(Icon(portrait.DecorationIcon).Handle, min, max);
    }

    private static void DrawContents(ImDrawListPtr draw, Vector2 origin, float scale, PlateDesign design, Catalog catalog, PlateContents c, GameFonts fonts)
    {
        using var axisLock = fonts.Axis.TryLock(out _);
        using var trumpLock = fonts.Trump.TryLock(out _);
        using var jupiterLock = fonts.Jupiter.TryLock(out _);
        using var miedingerLock = fonts.Miedinger.TryLock(out _);
        if (axisLock == null || trumpLock == null || jupiterLock == null || miedingerLock == null) return;
        var axis = axisLock.ImFont;
        var trump = trumpLock.ImFont;
        var jupiter = jupiterLock.ImFont;
        var miedinger = miedingerLock.ImFont;
        LoadColours();

        Vector2 At(float px, float py) => origin + new Vector2((px - ViewX) * scale, (py - ViewY) * scale);
        var step = MathF.Max(1f, MathF.Round(scale));
        const uint shadowColour = 0x80000000;

        float Line(ImFontPtr font, float lineRatio, float fontSize, string text, float bx, float by, float bw, float bh,
            Across across, Down down, uint colour, uint edge = 0, bool shadow = false)
        {
            if (text.Length == 0) return 0f;
            var pixels = fontSize * 4f / 3f * scale;
            var width = Measure(font, pixels, text);
            var lineHeight = lineRatio * fontSize * scale;
            var box = At(bx, by);
            var tx = across == Across.Right ? box.X + bw * scale - width : across == Across.Centre ? box.X + (bw * scale - width) / 2 : box.X;
            var ty = down == Down.Bottom ? box.Y + bh * scale - lineHeight : down == Down.Middle ? box.Y + (bh * scale - lineHeight) / 2 : box.Y;
            var position = new Vector2(MathF.Round(tx), MathF.Round(ty));
            if (shadow) draw.AddText(font, pixels, position + new Vector2(0, step), shadowColour, text);
            if (edge != 0)
            {
                for (var dx = -1; dx <= 1; dx++)
                for (var dy = -1; dy <= 1; dy++)
                    if (dx != 0 || dy != 0) draw.AddText(font, pixels, position + new Vector2(dx * step, dy * step), edge, text);
            }

            draw.AddText(font, pixels, position, colour, text);
            return width / scale;
        }

        var card = Plugin.TextureProvider.GetFromGame("ui/uld/CharacterCard_hr1.tex").GetWrapOrEmpty();
        void Part(float sx, float sy, float sw, float sh, float dx, float dy, float dw, float dh, float alpha = 1f)
        {
            draw.AddImage(card.Handle, At(dx, dy), At(dx + dw, dy + dh), new Vector2(sx / 192f, sy / 48f), new Vector2((sx + sw) / 192f, (sy + sh) / 48f),
                ImGui.GetColorU32(new Vector4(1f, 1f, 1f, alpha)));
        }

        var body = catalog.Find(PlatePart.Base, design.Base) is { Font: 2 } ? 1 : 0;
        var top = catalog.Find(PlatePart.Top, design.Top) is { Font: > 0 } topItem ? Math.Min(topItem.Font - 1, 1) : body;
        var bottom = catalog.Find(PlatePart.Bottom, design.Bottom) is { Font: > 0 } bottomItem ? Math.Min(bottomItem.Font - 1, 1) : body;
        var x = design.PortraitLeft ? 310f : 20f;

        if (c.Title.Length == 0)
        {
            Line(trump, TrumpLine, 24, c.Name, 18, 12, 400, 24, Across.Left, Down.Middle, textColours![top], shadow: true);
        }
        else if (c.TitleAbove)
        {
            Line(axis, AxisLine, 12, c.Title, 18, 4, 400, 12, Across.Left, Down.Middle, titleColours![top], shadow: true);
            Line(trump, TrumpLine, 24, c.Name, 18, 20, 400, 24, Across.Left, Down.Middle, textColours![top], shadow: true);
        }
        else
        {
            Line(trump, TrumpLine, 24, c.Name, 18, 4, 400, 24, Across.Left, Down.Middle, textColours![top], shadow: true);
            Line(axis, AxisLine, 12, c.Title, 18, 32, 400, 12, Across.Left, Down.Middle, titleColours![top], shadow: true);
        }

        if (c.World.Length > 0)
        {
            var worldWidth = Line(axis, AxisLine, 14, c.World, 520, 4, 180, 24, Across.Right, Down.Middle, 0xFFFFFFFF, worldEdgeColour);
            var mark = Plugin.TextureProvider.GetFromGame("ui/uld/DTR_hr1.tex").GetWrapOrEmpty();
            draw.AddImage(mark.Handle, At(700 - worldWidth - 28, 3), At(700 - worldWidth, 27), new Vector2(168f / 224f, 0f), new Vector2(1f, 48f / 288f));
        }

        if (c.JobId >= 1 && c.JobId <= JobIconCell.Length)
        {
            var cell = JobIconCell[c.JobId - 1];
            var jobs = Plugin.TextureProvider.GetFromGame("ui/uld/PVPClassJobIcon_hr1.tex").GetWrapOrEmpty();
            var uv = new Vector2(cell % 5 * 112f / 560f, cell / 5 * 112f / 1008f);
            draw.AddImage(jobs.Handle, At(x, 64), At(x + 56, 120), uv, uv + new Vector2(112f / 560f, 112f / 1008f));
        }

        Line(miedinger, MiedingerLine, 14, c.LevelText, x + 62, 66, 200, 18, Across.Left, Down.Middle, textColours![body]);
        var jobWidth = Line(jupiter, JupiterLine, 28, c.JobName, x + 60, 96, 200, 24, Across.Left, Down.Bottom, textColours![body]);
        Line(axis, AxisLine, 12, c.JobNote, x + 64 + jobWidth, 96, 200, 24, Across.Left, Down.Bottom, textColours![body]);

        if (c.RankIcon != 0)
        {
            var rank = Plugin.TextureProvider.GetFromGameIcon(new GameIconLookup(c.RankIcon)).GetWrapOrEmpty();
            draw.AddImage(rank.Handle, At(x + 8, 120), At(x + 48, 160));
            Line(axis, AxisLine, 14, c.RankName, x + 60, 132, 256, 18, Across.Left, Down.Middle, textColours![body]);
        }

        Line(axis, AxisLine, 14, c.FreeCompany, x + 60, 172, 256, 18, Across.Left, Down.Middle, textColours![body]);

        Part(0, 0, 48, 48, x + 16, 210, 24, 24);
        Line(trump, TrumpLine, 24, c.FirstHourLabel, x + 60, 210, 40, 24, Across.Left, Down.Middle, textColours![body]);
        Line(trump, TrumpLine, 24, c.SecondHourLabel, x + 210, 210, 40, 24, Across.Left, Down.Middle, textColours![body]);
        for (var row = 0; row < 2; row++)
        {
            var y = 234 + row * 24;
            var hours = row == 0 ? c.Weekdays : c.Weekends;
            Line(axis, AxisLine, 12, row == 0 ? c.WeekdaysLabel : c.WeekendsLabel, x - 8, y, 68, 24, Across.Centre, Down.Middle, textColours![body]);
            for (var hour = 0; hour < 24; hour++)
            {
                var cx = x + 72 + hour * 12 + (hour >= 12 ? 4 : 0);
                Part(144, 0, 24, 48, cx, y, 12, 24, 0.5f);
                if ((hours & (1u << hour)) != 0) Part(168, 0, 24, 48, cx, y, 12, 24);
            }
        }

        Part(48, 0, 48, 48, x + 16, 294, 24, 24);
        for (var i = 0; i < c.PlayStyleIcons.Count && i < 6; i++)
        {
            var icon = Plugin.TextureProvider.GetFromGameIcon(new GameIconLookup(c.PlayStyleIcons[i])).GetWrapOrEmpty();
            draw.AddImage(icon.Handle, At(x + 60 + i * 40, 290), At(x + 92 + i * 40, 322));
        }

        var lines = Wrap(axis, 12 * 4f / 3f * scale, c.Comment, 396 * scale, 4);
        for (var i = 0; i < lines.Count; i++)
            Line(axis, AxisLine, 12, lines[i], x + 6, 336 + i * 14, 396, 14, Across.Left, Down.Top, textColours![bottom]);
    }

    private static float Measure(ImFontPtr font, float pixels, string text)
    {
        ImGui.PushFont(font);
        var width = ImGui.CalcTextSize(text).X * pixels / ImGui.GetFontSize();
        ImGui.PopFont();
        return width;
    }

    private static List<string> Wrap(ImFontPtr font, float pixels, string text, float maxWidth, int maxLines)
    {
        var lines = new List<string>();
        var line = string.Empty;
        bool Fits(string s) => Measure(font, pixels, s) <= maxWidth;
        foreach (var raw in text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            var word = raw;
            var candidate = line.Length == 0 ? word : line + " " + word;
            if (Fits(candidate))
            {
                line = candidate;
                continue;
            }

            if (line.Length > 0) lines.Add(line);
            while (word.Length > 1 && !Fits(word))
            {
                var cut = word.Length - 1;
                while (cut > 1 && !Fits(word[..cut])) cut--;
                lines.Add(word[..cut]);
                word = word[cut..];
            }

            line = word;
        }

        if (line.Length > 0) lines.Add(line);
        if (lines.Count > maxLines)
        {
            lines.RemoveRange(maxLines, lines.Count - maxLines);
            var last = lines[maxLines - 1];
            while (last.Length > 1 && !Fits(last + "…")) last = last[..^1];
            lines[maxLines - 1] = last + "…";
        }

        return lines;
    }

    private static void LoadColours()
    {
        if (textColours != null) return;
        var sheet = Plugin.DataManager.GetExcelSheet<UIColor>();
        uint Colour(uint row)
        {
            var rgba = sheet.TryGetRow(row, out var colour) ? colour.Dark : 0xFFFFFFFF;
            return 0xFF000000 | (rgba >> 8 & 0xFF) << 16 | (rgba >> 16 & 0xFF) << 8 | (rgba >> 24 & 0xFF);
        }

        titleColours = [Colour(39), Colour(30)];
        worldEdgeColour = Colour(54);
        textColours = [Colour(1), Colour(7)];
    }
}
