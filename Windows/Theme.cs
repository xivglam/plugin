using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;

namespace Xivglam.Windows;

internal static class Theme
{
    public static readonly Vector4 Page = Rgb(0x111318);
    public static readonly Vector4 Raised = Rgb(0x191C23);
    public static readonly Vector4 Inset = Rgb(0x0D0F13);
    public static readonly Vector4 Float = Rgb(0x1D2028);
    public static readonly Vector4 Surface = Rgb(0x222631);
    public static readonly Vector4 SurfaceHover = Rgb(0x2A2F3C);
    public static readonly Vector4 SurfaceActive = Rgb(0x1D212A);
    public static readonly Vector4 RowHover = Rgb(0x20242D);
    public static readonly Vector4 RowOn = Rgb(0x262A35);
    public static readonly Vector4 BarTop = Rgb(0x1B1E26);
    public static readonly Vector4 BarBottom = Rgb(0x15181E);
    public static readonly Vector4 Line = Rgb(0x2A2E39);
    public static readonly Vector4 LineStrong = Rgb(0x3A3F4D);
    public static readonly Vector4 LineHover = Rgb(0x565C6E);
    public static readonly Vector4 Text = Rgb(0xEBE8E0);
    public static readonly Vector4 Dim = Rgb(0xA09F9A);
    public static readonly Vector4 Accent = Rgb(0xB4B8C2);
    public static readonly Vector4 AccentStrong = Rgb(0xCFD2DA);
    public static readonly Vector4 AccentDeep = Rgb(0x9A9EAA);
    public static readonly Vector4 AccentInk = Rgb(0x14161B);
    public static readonly Vector4 Good = Rgb(0x7FCF95);
    public static readonly Vector4 Warning = Rgb(0xE0B45C);
    public static readonly Vector4 Error = Rgb(0xE2776B);
    public static readonly Vector4 CheckerA = Rgb(0x23262E);
    public static readonly Vector4 CheckerB = Rgb(0x1C1F26);
    public static readonly Vector4 PictureTop = Rgb(0x2D323E);
    public static readonly Vector4 PictureBottom = Rgb(0x1B1E26);
    public static readonly Vector4 Chip = Rgb(0x0D0F13) with { W = 0.82f };

    private static readonly Vector4 Nothing = Vector4.Zero;
    private static readonly Vector4 ToolOn = Accent with { W = 0.14f };
    private static readonly Vector4 ToolOnLine = Accent with { W = 0.4f };
    private static readonly Vector4 ToolOff = Vector4.Lerp(Raised, Dim, 0.32f);

    private const float Radius = 8, SmallRadius = 6;

    private static readonly (ImGuiCol What, Vector4 Colour)[] Colours =
    [
        (ImGuiCol.Text, Text),
        (ImGuiCol.TextDisabled, Dim),
        (ImGuiCol.ChildBg, Nothing),
        (ImGuiCol.PopupBg, Float),
        (ImGuiCol.Border, LineStrong),
        (ImGuiCol.BorderShadow, Nothing),
        (ImGuiCol.FrameBg, Inset),
        (ImGuiCol.FrameBgHovered, Inset),
        (ImGuiCol.FrameBgActive, Inset),
        (ImGuiCol.TitleBg, BarBottom),
        (ImGuiCol.TitleBgActive, BarTop),
        (ImGuiCol.TitleBgCollapsed, BarBottom),
        (ImGuiCol.ScrollbarBg, Nothing),
        (ImGuiCol.ScrollbarGrab, LineStrong),
        (ImGuiCol.ScrollbarGrabHovered, LineHover),
        (ImGuiCol.ScrollbarGrabActive, LineHover),
        (ImGuiCol.CheckMark, AccentStrong),
        (ImGuiCol.Button, Surface),
        (ImGuiCol.ButtonHovered, SurfaceHover),
        (ImGuiCol.ButtonActive, SurfaceActive),
        (ImGuiCol.Header, RowOn),
        (ImGuiCol.HeaderHovered, RowOn),
        (ImGuiCol.HeaderActive, SurfaceActive),
        (ImGuiCol.Separator, Line),
        (ImGuiCol.SeparatorHovered, LineHover),
        (ImGuiCol.SeparatorActive, Accent),
        (ImGuiCol.ResizeGrip, LineStrong),
        (ImGuiCol.ResizeGripHovered, LineHover),
        (ImGuiCol.ResizeGripActive, Accent),
        (ImGuiCol.TextSelectedBg, Accent with { W = 0.35f }),
        (ImGuiCol.DragDropTarget, AccentStrong),
        (ImGuiCol.NavHighlight, Accent),
    ];

    private static readonly (ImGuiStyleVar What, float Size)[] Radii =
    [
        (ImGuiStyleVar.WindowRounding, Radius),
        (ImGuiStyleVar.ChildRounding, Radius),
        (ImGuiStyleVar.PopupRounding, Radius),
        (ImGuiStyleVar.FrameRounding, SmallRadius),
        (ImGuiStyleVar.GrabRounding, SmallRadius),
        (ImGuiStyleVar.ScrollbarRounding, Radius),
    ];

    private static readonly ImGuiStyleVar[] Borders =
        [ImGuiStyleVar.WindowBorderSize, ImGuiStyleVar.ChildBorderSize, ImGuiStyleVar.PopupBorderSize, ImGuiStyleVar.FrameBorderSize];

    private static float Hairline => MathF.Max(1f, MathF.Round(ImGuiHelpers.GlobalScale));

    public static void Push(Vector4 ground)
    {
        ImGui.PushStyleColor(ImGuiCol.WindowBg, ground);
        foreach (var (what, colour) in Colours) ImGui.PushStyleColor(what, colour);
        foreach (var (what, size) in Radii) ImGui.PushStyleVar(what, size * ImGuiHelpers.GlobalScale);
        foreach (var what in Borders) ImGui.PushStyleVar(what, Hairline);
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(8 * ImGuiHelpers.GlobalScale, ImGui.GetStyle().FramePadding.Y));
    }

    public static void Pop()
    {
        ImGui.PopStyleVar(Radii.Length + Borders.Length + 1);
        ImGui.PopStyleColor(Colours.Length + 1);
    }

    public static uint U32(Vector4 colour) => ImGui.GetColorU32(colour);

    public static bool ToolButton(string id, LineIcon icon, bool enabled, bool on)
    {
        bool clicked;
        using (ImRaii.Disabled(!enabled))
        using (ImRaii.PushColor(ImGuiCol.Button, on ? ToolOn : Nothing).Push(ImGuiCol.ButtonHovered, RowOn).Push(ImGuiCol.ButtonActive, SurfaceActive).Push(ImGuiCol.Border, on ? ToolOnLine : Nothing))
            clicked = ImGui.Button("###" + id, new Vector2(ImGui.GetFrameHeight()));
        var colour = !enabled ? ToolOff : on ? AccentStrong : ImGui.IsItemHovered() ? Text : Dim;
        icon.Draw(ImGui.GetWindowDrawList(), (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) / 2, ImGui.GetFontSize() * 1.06f, U32(colour));
        return clicked;
    }

    public static void Label(string text)
    {
        ImGui.GetWindowDrawList().AddText(ImGui.GetCursorScreenPos(), U32(Dim), text);
        ImGui.Dummy(ImGui.CalcTextSize(text));
    }

    public static bool PrimaryButton(string label, Vector2 size = default)
    {
        using var colours = ImRaii.PushColor(ImGuiCol.Button, Accent).Push(ImGuiCol.ButtonHovered, AccentStrong).Push(ImGuiCol.ButtonActive, AccentDeep)
            .Push(ImGuiCol.Border, Accent).Push(ImGuiCol.Text, AccentInk);
        return ImGui.Button(label, size);
    }

    public static bool Checkbox(string label, ref bool on)
    {
        using var colours = ImRaii.PushColor(ImGuiCol.FrameBg, Accent, on).Push(ImGuiCol.FrameBgHovered, AccentStrong, on).Push(ImGuiCol.FrameBgActive, AccentDeep, on)
            .Push(ImGuiCol.Border, Accent, on).Push(ImGuiCol.CheckMark, AccentInk, on);
        return ImGui.Checkbox(label, ref on);
    }

    public static ImRaii.ComboDisposable Combo(string id, string shown, ImGuiComboFlags flags)
    {
        var draw = ImGui.GetWindowDrawList();
        var height = ImGui.GetFrameHeight();
        var right = ImGui.GetCursorScreenPos() + new Vector2(ImGui.CalcItemWidth(), 0);
        var combo = ImRaii.Combo(id, shown, flags | ImGuiComboFlags.NoArrowButton);
        var edge = Hairline + 1;
        draw.AddRectFilled(right + new Vector2(-height, edge), right + new Vector2(-edge, height - edge), U32(Inset), CardRadius);
        Icons.Chevron.Draw(draw, right + new Vector2(-height / 2, height / 2), ImGui.GetFontSize() * 0.75f, U32(Dim));
        return combo;
    }

    public static bool Row(string id, bool on, float height)
    {
        bool clicked;
        using (ImRaii.PushColor(ImGuiCol.Header, Nothing).Push(ImGuiCol.HeaderHovered, Nothing).Push(ImGuiCol.HeaderActive, Nothing))
            clicked = ImGui.Selectable("###" + id, on, ImGuiSelectableFlags.None, new Vector2(0, height));
        var hovered = ImGui.IsItemHovered();
        if (!on && !hovered) return clicked;

        var draw = ImGui.GetWindowDrawList();
        var min = ImGui.GetItemRectMin() with { X = MathF.Max(ImGui.GetItemRectMin().X, draw.GetClipRectMin().X) };
        var max = ImGui.GetItemRectMax() with { X = MathF.Min(ImGui.GetItemRectMax().X, draw.GetClipRectMax().X) };
        if (on) draw.AddRectFilled(min, new Vector2(min.X + CardRadius * 3, max.Y), U32(Accent), CardRadius, ImDrawFlags.RoundCornersLeft);
        draw.AddRectFilled(on ? min + new Vector2(2 * ImGuiHelpers.GlobalScale, 0) : min, max, U32(on ? RowOn : RowHover), CardRadius);
        return clicked;
    }

    public static void Checkerboard(ImDrawListPtr draw, Vector2 min, Vector2 max)
    {
        var tile = MathF.Round(12 * ImGuiHelpers.GlobalScale);
        draw.AddRectFilled(min, max, U32(CheckerA), PanelRadius);
        var colour = U32(CheckerB);
        var (columns, rows) = ((int)MathF.Ceiling((max.X - min.X) / tile), (int)MathF.Ceiling((max.Y - min.Y) / tile));
        for (var row = 0; row < rows; row++)
        for (var column = row & 1; column < columns; column += 2)
        {
            if ((row == 0 || row == rows - 1) && (column == 0 || column == columns - 1)) continue;
            var corner = min + new Vector2(column, row) * tile;
            draw.AddRectFilled(corner, Vector2.Min(corner + new Vector2(tile), max), colour);
        }
    }

    public static void Frame(ImDrawListPtr draw, Vector2 min, Vector2 max, Vector4 colour, float radius)
        => draw.AddRect(min, max, U32(colour), radius, ImDrawFlags.None, Hairline);

    public static float CardRadius => SmallRadius * ImGuiHelpers.GlobalScale;

    public static float PanelRadius => Radius * ImGuiHelpers.GlobalScale;

    private static Vector4 Rgb(uint colour) => new((colour >> 16 & 255) / 255f, (colour >> 8 & 255) / 255f, (colour & 255) / 255f, 1f);
}

internal abstract class ThemedWindow(string name, ImGuiWindowFlags flags = ImGuiWindowFlags.None) : Window(name, flags)
{
    protected virtual Vector4 Ground => Theme.Page;

    public override void PreDraw() => Theme.Push(Ground);

    public override void PostDraw() => Theme.Pop();
}
