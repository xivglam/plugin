using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin.Services;

namespace Xivglam.Windows;

internal sealed partial class PortraitHelper : IDisposable
{
    private readonly Plugin plugin;
    private PortraitCodes.Preset? opened;
    private bool ready;
    private bool failing;

    private (PortraitCodes.Preset Preset, Task<Picture?> Picture)? saving;

    private (SavedPortrait Entry, PortraitCodes.Preset Preset, int Frames)? unseen;
    private string clipboardText = string.Empty;
    private PortraitCodes.Preset? clipboardPreset;

    public PortraitHelper(Plugin plugin, WindowSystem windows)
    {
        this.plugin = plugin;
        Browser = new PresetBrowser(this);
        windows.AddWindow(new PortraitBarWindow(plugin, this));
        windows.AddWindow(Browser);

        var nameless = Config.Portraits.Where(p => p.Id == Guid.Empty).ToList();
        foreach (var entry in nameless) entry.Id = Guid.NewGuid();
        if (nameless.Count > 0) Config.Save();
        Plugin.Framework.Update += OnFrameworkUpdate;
    }

    public Configuration Config => plugin.Configuration;

    public Plugin Owner => plugin;

    public PresetBrowser Browser { get; }

    public PortraitPictures Pictures { get; } = new();

    public PortraitEditorWindow? GameWindow { get; private set; }

    public PortraitCodes.Preset? Current { get; private set; }

    public PortraitParts ImportParts { get; set; } = PortraitParts.All;

    public PortraitCodes.Preset? OnClipboard
    {
        get
        {
            var text = Clipboard.Text;
            if (ReferenceEquals(text, clipboardText)) return clipboardPreset;
            clipboardText = text;
            clipboardPreset = TryRead(text, out var preset, out _) ? preset : null;
            return clipboardPreset;
        }
    }

    public bool CanReset => opened != null && Current != null && !opened.LooksLike(Current);

    public string Subject => GameWindow switch
    {
        { ForPlate: true } => Loc.T("Adventurer Plate"),
        { GearSetNumber: > 0 } window => $"{Loc.T("Gear Set")} #{window.GearSetNumber}: {window.GearSetName}",
        _ => Loc.T("Portrait"),
    };

    public string SuggestedName => GameWindow is { ForPlate: false, GearSetName.Length: > 0 } window ? window.GearSetName : Subject;

    public void Dispose()
    {
        Plugin.Framework.Update -= OnFrameworkUpdate;
        Pictures.Dispose();
    }

    private void OnFrameworkUpdate(IFramework framework)
    {
        var complete = false;
        try
        {
            GameWindow = Plugin.ClientState.IsLoggedIn ? PortraitEditor.ReadWindow() : null;
            Current = GameWindow != null ? PortraitEditor.Read(out complete) : null;
            opened = GameWindow != null ? opened ?? PortraitEditor.ReadOpened() : null;
            if (!ready && Current != null)
                Plugin.Log.Debug($"Edit Portrait is ready: {GameWindow}, pose {Current.BannerTimeline} at {Current.AnimationProgress}, opened at {opened?.AnimationProgress}");
            if (ready && GameWindow == null) Pictures.Clear();
            ready = GameWindow != null && (ready || Current != null);
            failing = false;
        }
        catch (Exception ex)
        {
            if (!failing) Plugin.Log.Error(ex, "Reading the Edit Portrait window failed");
            failing = true;
            GameWindow = null;
            Current = null;
        }

        if (GameWindow == null)
        {
            Browser.IsOpen = false;
            saving = null;
            unseen = null;
        }

        LookAtUnseen(complete);
    }

    [GeneratedRegex(@"(?:^|[#&?])p=([^&\s]+)", RegexOptions.CultureInvariant)]
    private static partial Regex LinkPreset();

    public static bool TryRead(string? text, out PortraitCodes.Preset preset, out string error)
    {
        var value = (text ?? string.Empty).Trim();
        var link = LinkPreset().Match(value);
        if (link.Success)
        {
            try
            {
                value = Uri.UnescapeDataString(link.Groups[1].Value);
            }
            catch (UriFormatException)
            {
                value = link.Groups[1].Value;
            }
        }

        return PortraitCodes.TryDecodePreset(value, out preset, out error);
    }

    public void Copy()
    {
        if (Current != null) ImGui.SetClipboardText(PortraitCodes.EncodePreset(Current));
    }

    public void Reset()
    {
        if (opened != null) Apply(opened, PortraitParts.All);
    }

    public void Apply(PortraitCodes.Preset preset, PortraitParts parts) => PortraitEditor.Run(() =>
    {
        var report = PortraitEditor.Apply(preset, parts);
        if (!report.EditorReady)
        {
            plugin.Notice.Show(Loc.T("The portrait editor is not ready yet. Try again in a moment."));
            return;
        }

        if (report.Applied != PortraitParts.None) Browser.IsOpen = false;
        plugin.Notice.ShowSkipped(report.Skipped);
    }, _ => plugin.Notice.Show(Loc.T("Applying the portrait failed. See /xllog for details.")));

    public void StartSaving() => saving = Current != null ? (Current, TakePicture()) : null;

    public void FinishSaving(string name, IEnumerable<Guid> tags)
    {
        if (saving is not { } portrait) return;
        saving = null;
        _ = KeepPicture(AddPreset(name, portrait.Preset, tags), portrait.Picture);
    }

    public void ImportCode(Guid? tag)
    {
        if (TryRead(ImGui.GetClipboardText(), out var preset, out var error)) AddPreset(string.Empty, preset, tag != null ? [tag.Value] : []);
        else plugin.Notice.Show(error);
    }

    private SavedPortrait AddPreset(string name, PortraitCodes.Preset preset, IEnumerable<Guid> tags)
    {
        name = name.Trim();
        var entry = new SavedPortrait
        {
            Id = Guid.NewGuid(),
            Name = name.Length > 0 ? name : Loc.T("Untitled portrait"),
            Code = PortraitCodes.EncodePreset(preset),
            Tags = [.. tags],
        };
        Config.Portraits.Insert(0, entry);
        Config.Save();
        Browser.ShowNewest();
        return entry;
    }

    public void Load(SavedPortrait entry, PortraitCodes.Preset preset)
    {
        unseen = PortraitPictures.Has(entry.Id) ? null : (entry, preset, 0);
        Apply(preset, PortraitParts.All);
    }

    public void DeletePreset(SavedPortrait entry)
    {
        Config.Portraits.Remove(entry);
        Config.Save();
        _ = Quietly("Deleting a portrait preset's picture", () => Task.Run(() => PortraitPictures.Delete(entry.Id)));
    }

    public void CopyImage(SavedPortrait entry, PortraitCodes.Preset preset, bool withFrame, bool withAccent)
        => _ = Quietly("Copying a portrait preset's picture", () => Pictures.Copy(entry, preset, withFrame, withAccent), Loc.T("Copying the image failed. See /xllog for details."));

    private void LookAtUnseen(bool complete)
    {
        if (unseen is not { } preset) return;
        var frames = complete && Current != null && preset.Preset.LooksLike(Current) ? preset.Frames + 1 : 0;
        unseen = frames < 20 ? preset with { Frames = frames } : null;
        if (unseen == null) _ = KeepPicture(preset.Entry, TakePicture());
    }

    private async Task<Picture?> TakePicture()
    {
        Picture? picture = null;
        await Quietly("Taking the portrait's picture", async () => picture = await Pictures.Take());
        return picture;
    }

    private Task KeepPicture(SavedPortrait entry, Task<Picture?> coming) => Quietly("Keeping a portrait preset's picture", async () =>
    {
        if (await coming is not { } picture) return;
        await Task.Run(() => PortraitPictures.Save(entry.Id, picture));
        await Plugin.Framework.RunOnTick(() =>
        {
            if (Config.Portraits.Contains(entry)) Pictures.Changed(entry.Id);
            else PortraitPictures.Delete(entry.Id);
        });
    });

    private async Task Quietly(string what, Func<Task> action, string? message = null)
    {
        try
        {
            await action();
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            Plugin.Log.Error(ex, what + " failed");
            if (message != null) await Plugin.Framework.RunOnTick(() => plugin.Notice.Show(message));
        }
    }

    public void DrawGrid()
    {
        if (!Config.PortraitGrid || Browser.IsOpen || GameWindow?.Preview is not { } preview) return;

        var (min, max) = (ImGuiHelpers.MainViewport.Pos + preview.Min, ImGuiHelpers.MainViewport.Pos + preview.Max);
        var draw = ImGui.GetBackgroundDrawList(ImGuiHelpers.MainViewport);
        var black = ImGui.GetColorU32(new Vector4(0f, 0f, 0f, 1f));
        var thickness = MathF.Max(1f, MathF.Round(ImGuiHelpers.GlobalScale));
        for (var i = 1; i <= 2; i++)
        {
            var x = MathF.Round(min.X + (max.X - min.X) * i / 3f);
            var y = MathF.Round(min.Y + (max.Y - min.Y) * i / 3f);
            draw.AddLine(new Vector2(x, min.Y), new Vector2(x, max.Y), black, thickness);
            draw.AddLine(new Vector2(min.X, y), new Vector2(max.X, y), black, thickness);
        }
    }

    public static void Tooltip(string text)
    {
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled)) ImGui.SetTooltip(text);
    }

    public static string PartName(PortraitParts part) => part switch
    {
        PortraitParts.Background => Loc.T("Background"),
        PortraitParts.Frame => Loc.T("Frame"),
        PortraitParts.Accent => Loc.T("Portrait accent"),
        PortraitParts.Pose => Loc.T("Pose and animation frame"),
        PortraitParts.Expression => Loc.T("Expression"),
        PortraitParts.Camera => Loc.T("Camera"),
        PortraitParts.Lighting => Loc.T("Lighting"),
        _ => Loc.T("Head and eye direction"),
    };

    public static readonly PortraitParts[] AllParts =
    [
        PortraitParts.Background, PortraitParts.Frame, PortraitParts.Accent, PortraitParts.Pose,
        PortraitParts.Expression, PortraitParts.Camera, PortraitParts.Lighting, PortraitParts.Gaze,
    ];
}

internal sealed class PortraitBarWindow(Plugin plugin, PortraitHelper helper) : EditorBar("xivglamPortraitBar", plugin)
{
    private const string ImportPopup = "###importparts";
    private const string SavePopup = "###saveportrait";

    private const string OtherBar = "###HaselTweaks.Windows.PortraitHelperWindows.MenuBar_2EB82EC0";

    private readonly HashSet<Guid> tags = [];
    private string name = string.Empty;

    protected override EditWindow? GameWindow => helper.GameWindow?.Window;

    protected override string Subject => helper.Subject;

    protected override unsafe float Edge(EditWindow window)
    {
        var other = ImGuiP.FindWindowByName(OtherBar);
        return !other.IsNull && other.WasActive ? MathF.Min(window.Min.Y, other.Pos.Y - ImGuiHelpers.MainViewport.Pos.Y) : window.Min.Y;
    }

    protected override void DrawButtons()
    {
        var portrait = helper.Current;
        var pasted = helper.OnClipboard;
        var canPaste = portrait != null && pasted != null;
        var nothingToPaste = Loc.T("Copy a portrait code or a website link first.");

        if (Button("reset", Icons.Undo, Loc.T("Reset"), Loc.T("Puts the portrait back to how it was when you opened this window."), helper.CanReset))
            helper.Reset();
        if (Button("copy", Icons.Copy, Loc.T("Copy"), Loc.T("Copies this portrait as a preset code."), portrait != null))
            helper.Copy();
        if (Button("paste", Icons.Paste, Loc.T("Paste"), pasted == null ? nothingToPaste : Loc.T("Applies the preset code, or the website link, on the clipboard to this portrait."), canPaste) && pasted != null)
            helper.Apply(pasted, PortraitParts.All);
        if (Button("import", Icons.Import, Loc.T("Import"), pasted == null ? nothingToPaste : Loc.T("Choose which parts of the preset code on the clipboard to apply."), canPaste))
            ImGui.OpenPopup(ImportPopup);
        DrawImportPopup(pasted);

        Separator();
        if (Button("save", Icons.Save, Loc.T("Save to presets"), enabled: portrait != null))
        {
            helper.StartSaving();
            tags.Clear();
            if (helper.Browser is { IsOpen: true, Tag: { } tag }) tags.Add(tag);
            ImGui.OpenPopup(SavePopup);
        }

        if (AskName(SavePopup, helper.SuggestedName, ref name, () => PresetBrowser.DrawTagBoxes(helper.Config.PortraitTags, tags))) helper.FinishSaving(name, tags);
        if (Button("presets", Icons.List, Loc.T("Portrait presets"), on: helper.Browser.IsOpen))
            helper.Browser.Toggle();

        Separator();
        if (Button("grid", Icons.Grid, Loc.T("Grid"), Loc.T("Shows lines at the thirds of the picture."), on: helper.Config.PortraitGrid))
        {
            helper.Config.PortraitGrid = !helper.Config.PortraitGrid;
            helper.Config.Save();
        }

        Separator();
        if (Button("link", Icons.Link, Loc.T("Copy link"), Loc.T("Copies a link that opens this portrait on the website."), portrait != null) && portrait != null)
            ImGui.SetClipboardText(Website.PortraitLink(portrait));
    }

    private void DrawImportPopup(PortraitCodes.Preset? pasted)
    {
        using var popup = PopupUnderButton(ImportPopup);
        if (!popup) return;

        var parts = helper.ImportParts;
        foreach (var part in PortraitHelper.AllParts)
        {
            var on = parts.HasFlag(part);
            if (Theme.Checkbox(PortraitHelper.PartName(part) + "###part" + (int)part, ref on))
                parts = on ? parts | part : parts & ~part;
        }

        helper.ImportParts = parts;
        ImGui.Spacing();
        using (ImRaii.Disabled(parts == PortraitParts.None || pasted == null))
        {
            if (Theme.PrimaryButton(Loc.T("Apply") + "###importapply") && pasted != null)
            {
                helper.Apply(pasted, parts);
                ImGui.CloseCurrentPopup();
            }
        }
    }
}
