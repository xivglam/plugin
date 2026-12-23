using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Windowing;

namespace Xivglam.Windows;

internal sealed class Notice : ThemedWindow
{
    private readonly Plugin plugin;
    private string text = string.Empty;
    private int framesToCentre;

    public Notice(Plugin plugin)
        : base("xivglam###xivglamNotice", ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoCollapse | ImGuiWindowFlags.NoSavedSettings)
    {
        this.plugin = plugin;
        ShowCloseButton = false;
        AllowPinning = false;
        AllowClickthrough = false;
        AllowBackgroundBlur = false;
    }

    public void Show(string message)
    {
        text = message;
        IsOpen = true;
        RequestFocus = true;
        framesToCentre = 2;
    }

    public void ShowSkipped(IReadOnlyCollection<string> parts)
    {
        if (parts.Count > 0) Show(Loc.T("These parts were skipped:") + "\n" + string.Join('\n', parts.Select(p => "- " + p)));
        else IsOpen = false;
    }

    public override void PreOpenCheck()
    {
        if (!plugin.IsEditing) IsOpen = false;
    }

    public override bool DrawConditions()
    {
        var question = ImGuiP.GetTopMostPopupModal();
        return question.IsNull || !(question.Active || question.WasActive);
    }

    protected override Vector4 Ground => Theme.Raised;

    public override void PreDraw()
    {
        base.PreDraw();
        if (framesToCentre > 0)
        {
            framesToCentre--;
            ImGui.SetNextWindowPos(ImGuiHelpers.MainViewport.Pos + ImGuiHelpers.MainViewport.Size / 2, ImGuiCond.Always, new Vector2(0.5f, 0.5f));
        }

        ImGui.SetNextWindowSizeConstraints(new Vector2(240 * ImGuiHelpers.GlobalScale, 0), new Vector2(float.MaxValue));
    }

    public override void Draw()
    {
        ImGuiP.BringWindowToDisplayFront(ImGuiP.GetCurrentWindow());
        using var font = Loc.NeedsCjkFont ? plugin.CjkFont.Push() : null;
        ImGui.PushTextWrapPos(360 * ImGuiHelpers.GlobalScale);
        ImGui.TextUnformatted(text);
        ImGui.PopTextWrapPos();

        ImGui.Spacing();
        var width = 100 * ImGuiHelpers.GlobalScale;
        ImGui.SetCursorPosX((ImGui.GetWindowSize().X - width) / 2);
        if (Theme.PrimaryButton(Loc.T("OK") + "###ok", new Vector2(width, 0))) IsOpen = false;
    }
}
