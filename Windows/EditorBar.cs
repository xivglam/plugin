using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;

namespace Xivglam.Windows;

internal abstract class EditorBar : ThemedWindow
{
    private readonly Plugin plugin;
    private bool started;

    protected EditorBar(string id, Plugin plugin)
        : base("xivglam###" + id,
            ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoSavedSettings
            | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav | ImGuiWindowFlags.NoMove)
    {
        this.plugin = plugin;
        RespectCloseHotkey = false;
        DisableWindowSounds = true;
        DisableFadeInFadeOut = true;
        AllowPinning = false;
        AllowClickthrough = false;
    }

    protected abstract EditWindow? GameWindow { get; }

    protected abstract string Subject { get; }

    protected abstract void DrawButtons();

    protected virtual float Edge(EditWindow window) => window.Min.Y;

    protected override Vector4 Ground => Theme.Raised;

    public override void PreOpenCheck() => IsOpen = GameWindow != null;

    public override void PreDraw()
    {
        base.PreDraw();
        if (GameWindow is not { } window) return;
        var screen = ImGuiHelpers.MainViewport.Pos;
        var edge = Edge(window);
        var height = ImGui.GetFrameHeight() + ImGui.GetStyle().WindowPadding.Y * 2;

        if (edge >= height) ImGui.SetNextWindowPos(screen + new Vector2(window.Min.X, edge), ImGuiCond.Always, new Vector2(0, 1));
        else ImGui.SetNextWindowPos(screen + new Vector2(window.Min.X, window.Max.Y), ImGuiCond.Always, Vector2.Zero);
        ImGui.SetNextWindowSizeConstraints(new Vector2(window.Max.X - window.Min.X, 0), new Vector2(float.MaxValue));
    }

    public override void Draw()
    {
        using var font = Loc.NeedsCjkFont ? plugin.CjkFont.Push() : null;
        started = false;
        DrawButtons();

        Separator();
        Next();
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted(Subject);
    }

    protected bool Button(string id, LineIcon icon, string name, string? help = null, bool enabled = true, bool on = false)
    {
        Next();
        var clicked = Theme.ToolButton(id, icon, enabled, on);
        if (!ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled)) return clicked;
        using var tooltip = ImRaii.Tooltip();
        ImGui.TextUnformatted(name);
        if (help == null) return clicked;
        ImGui.PushTextWrapPos(420 * ImGuiHelpers.GlobalScale);
        using (ImRaii.PushColor(ImGuiCol.Text, ImGui.GetColorU32(ImGuiCol.TextDisabled)))
            ImGui.TextUnformatted(help);
        ImGui.PopTextWrapPos();
        return clicked;
    }

    protected void Separator()
    {
        Next();
        var top = ImGui.GetCursorScreenPos();
        var height = ImGui.GetFrameHeight();
        var width = MathF.Max(1f, MathF.Round(ImGuiHelpers.GlobalScale));
        ImGui.GetWindowDrawList().AddRectFilled(top + new Vector2(0, height * 0.15f), top + new Vector2(width, height * 0.85f), Theme.U32(Theme.LineStrong));
        ImGui.Dummy(new Vector2(width, height));
    }

    private void Next()
    {
        if (started) ImGui.SameLine();
        started = true;
    }

    protected static ImRaii.PopupDisposable PopupUnderButton(string popup)
    {
        ImGui.SetNextWindowPos(new Vector2(ImGui.GetItemRectMin().X, ImGui.GetItemRectMax().Y + ImGui.GetStyle().WindowPadding.Y), ImGuiCond.Appearing);
        return ImRaii.Popup(popup);
    }

    protected static bool AskName(string popup, string suggested, ref string name, Action? more = null)
    {
        using var open = PopupUnderButton(popup);
        if (!open) return false;
        if (ImGui.IsWindowAppearing())
        {
            name = suggested;
            ImGui.SetKeyboardFocusHere();
        }

        ImGui.SetNextItemWidth(220 * ImGuiHelpers.GlobalScale);
        var save = ImGui.InputTextWithHint("###name", Loc.T("Name"), ref name, 60, ImGuiInputTextFlags.EnterReturnsTrue | ImGuiInputTextFlags.AutoSelectAll);
        ImGui.SameLine();
        save |= Theme.PrimaryButton(Loc.T("Save") + "###save");
        more?.Invoke();
        if (save) ImGui.CloseCurrentPopup();
        return save;
    }
}
