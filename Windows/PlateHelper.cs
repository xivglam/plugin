using System;
using System.Linq;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin.Services;

namespace Xivglam.Windows;

internal sealed class PlateHelper : IDisposable
{
    private static readonly TimeSpan TimeToShow = TimeSpan.FromSeconds(2);

    private readonly Plugin plugin;
    private string clipboardText = string.Empty;
    private PlateDesign? clipboardDesign;
    private bool failing;
    private (PlateDesign Design, DateTime Until)? expected;

    public PlateHelper(Plugin plugin, WindowSystem windows)
    {
        this.plugin = plugin;
        Editor = new PlateWindow(plugin, this);
        windows.AddWindow(new PlateBarWindow(plugin, this));
        windows.AddWindow(Editor);
        Plugin.Framework.Update += OnFrameworkUpdate;
    }

    public PlateWindow Editor { get; }

    public PlateEditorSnapshot? Snapshot { get; private set; }

    public PlateDesign? OnClipboard
    {
        get
        {
            var text = Clipboard.Text;
            if (ReferenceEquals(text, clipboardText)) return clipboardDesign;
            clipboardText = text;
            clipboardDesign = PlateCode.TryDecode(text, out var design, out _) ? design : null;
            return clipboardDesign;
        }
    }

    public void Dispose() => Plugin.Framework.Update -= OnFrameworkUpdate;

    private void OnFrameworkUpdate(IFramework framework)
    {
        try
        {
            Snapshot = Plugin.ClientState.IsLoggedIn ? GameInterop.ReadPlateEditor(plugin.Catalog) : null;
            failing = false;
        }
        catch (Exception ex)
        {
            if (!failing) Plugin.Log.Error(ex, "Reading the Edit Plate window failed");
            failing = true;
            Snapshot = null;
        }

        CheckApplied();
    }

    private void CheckApplied()
    {
        if (expected is not { } wanted) return;
        if (Snapshot == null || Snapshot.Current.LooksLike(wanted.Design)) expected = null;
        else if (DateTime.UtcNow > wanted.Until)
        {
            expected = null;
            Plugin.Log.Warning("The Edit Plate window does not show the design that was applied");
            plugin.Notice.Show(Loc.T("The Edit Plate window did not take the whole design. Try again in a moment. If that does not help, xivglam needs an update."));
        }
    }

    public void Apply(PlateDesign design, Action? loaded = null)
    {
        var copy = design.Clone();
        Plugin.Framework.RunOnTick(() =>
        {
            try
            {
                var result = GameInterop.Apply(copy, plugin.Catalog);
                if (!result.EditorOpen) return;

                expected = (result.Expected, DateTime.UtcNow + TimeToShow);
                loaded?.Invoke();
                plugin.Notice.ShowSkipped(
                [
                    .. result.SkippedLocked.Select(part => Loc.T("{0} (not unlocked)", part)),
                    .. result.SkippedUnknown.Select(part => Loc.T("{0} (not in this game version)", part)),
                ]);
            }
            catch (Exception ex)
            {
                Plugin.Log.Error(ex, "Applying the design failed");
                plugin.Notice.Show(Loc.T("Applying failed. See /xllog for details."));
            }
        }, delayTicks: 1);
    }

    public SavedDesign AddToLibrary(PlateDesign design, string name)
    {
        var entry = new SavedDesign();
        plugin.Configuration.Designs.Insert(0, entry);
        Store(entry, design, name);
        return entry;
    }

    public void Store(SavedDesign entry, PlateDesign design, string name)
    {
        var named = design.Clone();
        named.Name = string.IsNullOrWhiteSpace(name) ? Loc.T("Untitled plate") : name.Trim();
        entry.Code = PlateCode.Encode(named);
        entry.Name = PlateCode.TryDecode(entry.Code, out var stored, out _) ? stored.Name : named.Name;
        entry.Updated = DateTime.UtcNow;
        plugin.Configuration.Save();
    }
}

internal sealed class PlateBarWindow(Plugin plugin, PlateHelper helper) : EditorBar("xivglamPlateBar", plugin)
{
    private const string SavePopup = "###saveplate";
    private string name = string.Empty;

    protected override EditWindow? GameWindow => helper.Snapshot?.Window;

    protected override string Subject => Loc.T("Adventurer Plate");

    protected override void DrawButtons()
    {
        if (helper.Snapshot is not { } plate) return;
        var pasted = helper.OnClipboard;

        if (Button("reset", Icons.Undo, Loc.T("Reset"), Loc.T("Puts back the design your plate had when you opened this window."), !plate.Current.LooksLike(plate.Opened)))
            helper.Apply(plate.Opened);

        if (Button("copy", Icons.Copy, Loc.T("Copy"), Loc.T("Copies the design this window shows as a plate code.")))
            ImGui.SetClipboardText(PlateCode.Encode(plate.Current));

        var pasteHelp = pasted == null ? Loc.T("Copy a plate code or a website link first.") : Loc.T("Applies the plate code, or the website link, on the clipboard to this window.");
        if (Button("paste", Icons.Paste, Loc.T("Paste"), pasteHelp, pasted != null) && pasted != null)
            helper.Apply(pasted);

        if (Button("editor", Icons.Edit, Loc.T("Plate editor and library"), on: helper.Editor.IsOpen))
            helper.Editor.Toggle();

        Separator();
        if (Button("save", Icons.Save, Loc.T("Save to library"))) ImGui.OpenPopup(SavePopup);
        if (AskName(SavePopup, Loc.T("My plate"), ref name))
            helper.AddToLibrary(plate.Current, name);

        Separator();
        if (Button("link", Icons.Link, Loc.T("Copy link"), Loc.T("Copies a link that opens this design on the website.")))
            ImGui.SetClipboardText(Website.PlateLink(PlateCode.Encode(plate.Current)));
    }
}
