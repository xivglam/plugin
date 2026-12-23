using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;

namespace Xivglam.Windows;

internal sealed class PlateWindow : ThemedWindow
{
    private static readonly PlateItem NoneItem = new(0, "None", 0, 0, 0, 0, 0);
    private static readonly Vector2 StartSize = new(940, 850);

    private readonly Plugin plugin;
    private readonly PlateHelper helper;

    private PlateDesign design;
    private SavedDesign? saved;
    private string cleanCode;

    private string status = string.Empty;

    private Action? pendingAction;
    private bool openDiscardPopup;

    private string filter = string.Empty;
    private bool unlockedOnly;
    private readonly List<PlateItem> filtered = [];
    private string filteredKey = string.Empty;

    private PlateContents? contents;
    private DateTime contentsTime = DateTime.MinValue;
    private bool gameWindowWasOpen;

    private readonly Dictionary<uint, bool> unlockCache = new();
    private DateTime unlockCacheTime = DateTime.MinValue;
    private int unlockEpoch;

    public PlateWindow(Plugin plugin, PlateHelper helper)
        : base("xivglam###xivglamPlateEditor")
    {
        this.plugin = plugin;
        this.helper = helper;
        SizeCondition = ImGuiCond.FirstUseEver;
        SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new Vector2(780, 560),
            MaximumSize = new Vector2(float.MaxValue, float.MaxValue),
        };

        design = Catalog.DefaultDesign();
        cleanCode = PlateCode.Encode(design);
    }

    private Configuration Config => plugin.Configuration;

    private Catalog Catalog => plugin.Catalog;

    private bool IsDirty => PlateCode.Encode(design) != cleanCode;

    private void Import(string text)
    {
        if (!PlateCode.TryDecode(text, out var imported, out var error))
        {
            plugin.Notice.Show(error);
            return;
        }

        WithDiscardCheck(() =>
        {
            design = imported;
            saved = null;
            cleanCode = string.Empty;
            SetStatus(imported.Name.Length > 0
                ? Loc.T("Imported \"{0}\". Save it to keep it in your library.", imported.Name)
                : Loc.T("Imported the design. Save it to keep it in your library."));
        });
    }

    public override void PreOpenCheck()
    {
        var open = helper.Snapshot != null;
        if (open == gameWindowWasOpen) return;
        gameWindowWasOpen = open;
        if (open) return;

        IsOpen = false;
        if (!IsDirty) saved = null;
    }

    public override void OnOpen()
    {
        if (IsDirty || saved != null || helper.Snapshot is not { } plate) return;
        design = plate.Current.Clone();
        cleanCode = PlateCode.Encode(design);
        SetStatus(string.Empty);
    }

    public override void PreDraw()
    {
        base.PreDraw();
        if (helper.Snapshot is not { } plate) return;
        const float edge = 8f;
        var screen = ImGuiHelpers.MainViewport;
        var size = Vector2.Min(StartSize * ImGuiHelpers.GlobalScale, screen.Size - new Vector2(edge * 2));
        Size = size / ImGuiHelpers.GlobalScale;
        Position = screen.Pos + new Vector2(edge, MathF.Max(edge, MathF.Min(plate.Window.Min.Y, screen.Size.Y - size.Y - edge)));
        PositionCondition = ImGuiCond.FirstUseEver;
    }

    public override void Draw()
    {
        using var font = Loc.NeedsCjkFont ? plugin.CjkFont.Push() : null;

        var scale = ImGuiHelpers.GlobalScale;
        RefreshUnlockCache();
        if ((DateTime.UtcNow - contentsTime).TotalMilliseconds > 400)
        {
            contentsTime = DateTime.UtcNow;
            try
            {
                contents = GameInterop.ReadOwnPlateContents();
            }
            catch (Exception ex)
            {
                Plugin.Log.Error(ex, "Reading the plate contents failed");
                contents = null;
            }
        }

        using (ImRaii.PushColor(ImGuiCol.ChildBg, Theme.Raised).Push(ImGuiCol.Border, Theme.Line))
        using (var library = ImRaii.Child("library", new Vector2(210 * scale, 0), true))
        {
            if (library) DrawLibrary();
        }

        ImGui.SameLine();
        using (var editor = ImRaii.Child("editor", Vector2.Zero, false))
        {
            if (editor) DrawEditor(scale);
        }

        DrawDiscardPopup();
    }

    private void DrawLibrary()
    {
        var half = (ImGui.GetContentRegionAvail().X - ImGui.GetStyle().ItemSpacing.X) / 2;
        if (ImGui.Button(Loc.T("New") + "###new", new Vector2(half, 0)))
        {
            WithDiscardCheck(() =>
            {
                design = Catalog.DefaultDesign();
                saved = null;
                cleanCode = PlateCode.Encode(design);
                SetStatus(string.Empty);
            });
        }

        ImGui.SameLine();
        if (ImGui.Button(Loc.T("Import code") + "###import", new Vector2(half, 0)))
            Import(ImGui.GetClipboardText());
        Tooltip(Loc.T("Reads a plate code, or a share link, from the clipboard."));

        if (ImGui.Button(Loc.T("Load my plate's design") + "###loadplate", new Vector2(-1, 0)))
            LoadMyPlate();
        Tooltip(Loc.T("Puts the design the game's Edit Plate window shows now into the editor."));

        ImGui.Separator();
        ImGui.TextDisabled(Loc.T("My designs ({0})", Config.Designs.Count));

        SavedDesign? remove = null;
        SavedDesign? duplicate = null;
        for (var i = 0; i < Config.Designs.Count; i++)
        {
            var entry = Config.Designs[i];
            using var id = ImRaii.PushId(i);
            var label = string.IsNullOrWhiteSpace(entry.Name) ? Loc.T("Untitled plate") : entry.Name;
            var at = ImGui.GetCursorScreenPos() + new Vector2(5 * ImGuiHelpers.GlobalScale, 0);
            if (Theme.Row("entry", ReferenceEquals(entry, saved), ImGui.GetTextLineHeight()))
                WithDiscardCheck(() => Load(entry));
            ImGui.GetWindowDrawList().AddText(at, Theme.U32(Theme.Text), label);

            if (ImGui.BeginPopupContextItem("entry"))
            {
                if (ImGui.MenuItem(Loc.T("Copy code") + "###copy"))
                {
                    ImGui.SetClipboardText(entry.Code);
                    SetStatus(Loc.T("Plate code copied to the clipboard."));
                }

                if (ImGui.MenuItem(Loc.T("Duplicate") + "###duplicate")) duplicate = entry;
                if (ImGui.MenuItem(Loc.T("Delete") + "###delete")) remove = entry;
                ImGui.EndPopup();
            }
        }

        if (Config.Designs.Count == 0)
            ImGui.TextWrapped(Loc.T("Nothing saved yet. Right-click a saved design for more options."));

        if (duplicate != null)
        {
            var copyName = Loc.T("{0} (copy)", duplicate.Name);
            Config.Designs.Insert(Config.Designs.IndexOf(duplicate) + 1, new SavedDesign
            {
                Name = copyName,
                Code = RenameCode(duplicate.Code, copyName),
                Updated = DateTime.UtcNow,
            });
            Config.Save();
        }

        if (remove != null)
        {
            Config.Designs.Remove(remove);
            if (ReferenceEquals(remove, saved)) saved = null;
            Config.Save();
            SetStatus(Loc.T("Deleted \"{0}\".", remove.Name));
        }
    }

    private static string RenameCode(string code, string name)
    {
        if (!PlateCode.TryDecode(code, out var decoded, out _)) return code;
        decoded.Name = name;
        return PlateCode.Encode(decoded);
    }

    private void Load(SavedDesign entry)
    {
        if (!PlateCode.TryDecode(entry.Code, out var loaded, out var error))
        {
            plugin.Notice.Show(Loc.T("This saved design cannot be opened: {0}", error));
            return;
        }

        loaded.Name = entry.Name;
        design = loaded;
        saved = entry;
        cleanCode = PlateCode.Encode(design);
        SetStatus(string.Empty);
    }

    private void Save(bool asNew)
    {
        if (saved == null || asNew) saved = helper.AddToLibrary(design, design.Name);
        else helper.Store(saved, design, design.Name);

        PlateCode.TryDecode(saved.Code, out design, out _);
        cleanCode = saved.Code;
        SetStatus(Loc.T("Saved \"{0}\".", design.Name));
    }

    private void LoadMyPlate()
    {
        if (helper.Snapshot is not { } plate) return;
        WithDiscardCheck(() =>
        {
            design = plate.Current.Clone();
            design.Name = Loc.T("My plate");
            saved = null;
            cleanCode = string.Empty;
            SetStatus(Loc.T("Loaded the design your plate has now. Save it to keep it in your library."));
        });
    }

    private void DrawEditor(float scale)
    {
        ImGui.SetNextItemWidth(280 * scale);
        ImGui.InputTextWithHint("##name", Loc.T("Name this design"), ref design.Name, 40);
        ImGui.SameLine();
        if (ImGui.Button((saved != null ? Loc.T("Save") : Loc.T("Save to library")) + "###save")) Save(false);
        if (saved != null)
        {
            ImGui.SameLine();
            if (ImGui.Button(Loc.T("Save as new") + "###saveasnew")) Save(true);
        }

        if (IsDirty)
        {
            ImGui.SameLine();
            ImGui.TextColored(Theme.Warning, Loc.T("Unsaved changes"));
        }

        PlatePreview.Draw(design, Catalog, MathF.Min(ImGui.GetContentRegionAvail().X, 640 * scale), contents, GameInterop.ReadOwnPortrait(), plugin.Fonts);

        using (var table = ImRaii.Table("parts", 2, ImGuiTableFlags.SizingStretchSame))
        {
            if (table)
            {
                ImGui.TableNextColumn();
                DrawPresetPicker();
                ImGui.TableNextColumn();
                DrawPortraitSide();
                foreach (var part in PlateParts.All)
                {
                    ImGui.TableNextColumn();
                    DrawPartPicker(part, scale);
                }
            }
        }

        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();
        DrawShareAndApply();

        if (status.Length > 0)
        {
            ImGui.Spacing();
            using (ImRaii.PushColor(ImGuiCol.Text, Theme.Good))
                ImGui.TextWrapped(status);
        }
    }

    private void DrawPresetPicker()
    {
        var match = design.PortraitLeft ? null : Catalog.Presets.FirstOrDefault(p => PlateParts.All.All(part => p.Design[part] == design[part]));
        Theme.Label(Loc.Preset);
        ImGui.SetNextItemWidth(-1);
        using var combo = Theme.Combo("##preset", match?.Name ?? Loc.Custom, ImGuiComboFlags.HeightLarge);
        if (!combo) return;
        foreach (var preset in Catalog.Presets)
        {
            using var id = ImRaii.PushId((int)preset.Id);
            if (!ImGui.Selectable(preset.Name, ReferenceEquals(preset, match))) continue;
            var name = design.Name;
            design = preset.Design.Clone();
            design.Name = name;
        }
    }

    private void DrawPortraitSide()
    {
        Theme.Label(Loc.Layout);
        if (ImGui.RadioButton(Loc.LayoutNormal + "###layoutnormal", !design.PortraitLeft)) design.PortraitLeft = false;
        Tooltip(Loc.T("Portrait on the right"));
        ImGui.SameLine();
        if (ImGui.RadioButton(Loc.LayoutMirrored + "###layoutmirrored", design.PortraitLeft)) design.PortraitLeft = true;
        Tooltip(Loc.T("Portrait on the left"));
    }

    private void DrawPartPicker(PlatePart part, float scale)
    {
        var current = design[part];
        var currentItem = Catalog.Find(part, current);

        Theme.Label(part.Label());
        if (current != 0 && currentItem == null)
        {
            ImGui.SameLine();
            ImGui.TextColored(Theme.Warning, Loc.T("not in this game version"));
        }
        else if (currentItem != null && !IsUnlocked(currentItem.Condition))
        {
            ImGui.SameLine();
            ImGui.TextColored(Theme.Warning, Loc.T("not unlocked"));
        }

        ImGui.SetNextItemWidth(-1);
        using var combo = Theme.Combo($"##part{(int)part}", Catalog.NameOf(part, current), ImGuiComboFlags.HeightLargest);
        if (!combo) return;

        if (ImGui.IsWindowAppearing())
        {
            filter = string.Empty;
            ImGui.SetKeyboardFocusHere();
        }

        ImGui.SetNextItemWidth(240 * scale);
        ImGui.InputTextWithHint("##filter", Loc.T("Search"), ref filter, 64);
        ImGui.SameLine();
        Theme.Checkbox(Loc.Obtained + "###unlockedonly", ref unlockedOnly);

        var items = FilteredItems(part);
        var rowHeight = MathF.Round(46 * scale);
        var listSize = new Vector2(430 * scale, 368 * scale);
        using var list = ImRaii.Child("##items", listSize, false);
        if (!list) return;
        using var spacing = ImRaii.PushStyle(ImGuiStyleVar.ItemSpacing, Vector2.Zero);

        var first = Math.Clamp((int)(ImGui.GetScrollY() / rowHeight), 0, Math.Max(0, items.Count - 1));
        var last = Math.Min(items.Count, first + (int)(listSize.Y / rowHeight) + 2);
        if (first > 0) ImGui.Dummy(new Vector2(1, first * rowHeight));
        for (var i = first; i < last; i++)
            DrawPickerRow(part, items[i], current, rowHeight, scale);
        if (last < items.Count) ImGui.Dummy(new Vector2(1, (items.Count - last) * rowHeight));
        if (items.Count == 0) ImGui.TextDisabled(Loc.T("Nothing matches."));
    }

    private void DrawPickerRow(PlatePart part, PlateItem item, uint current, float rowHeight, float scale)
    {
        var position = ImGui.GetCursorScreenPos();
        if (Theme.Row($"item{item.Id}", item.Id == current, rowHeight))
        {
            design[part] = item.Id;
            ImGui.CloseCurrentPopup();
        }

        var draw = ImGui.GetWindowDrawList();
        var box = new Vector2(76 * scale, rowHeight - 6 * scale);
        var boxMin = position + new Vector2(4 * scale, 3 * scale);
        draw.AddRectFilled(boxMin, boxMin + box, Theme.U32(Theme.Surface), Theme.CardRadius / 2);
        if (item.Icon != 0)
        {
            var texture = PlatePreview.Icon(item.Icon);
            if (texture.Width > 0 && texture.Height > 0)
            {
                var fit = MathF.Min(box.X / texture.Width, box.Y / texture.Height);
                var size = new Vector2(texture.Width * fit, texture.Height * fit);
                var min = boxMin + (box - size) / 2;
                draw.AddImage(texture.Handle, min, min + size);
            }
        }

        var locked = item.Id != 0 && !IsUnlocked(item.Condition);
        var textColor = ImGui.GetColorU32(locked ? ImGuiCol.TextDisabled : ImGuiCol.Text);
        var textY = position.Y + (rowHeight - ImGui.GetTextLineHeight()) / 2;
        draw.AddText(new Vector2(boxMin.X + box.X + 8 * scale, textY), textColor, item.Name);
        if (locked)
        {
            var mark = Loc.T("not unlocked");
            var width = ImGui.CalcTextSize(mark).X;
            draw.AddText(new Vector2(position.X + ImGui.GetContentRegionAvail().X - width - 8 * scale, textY), ImGui.GetColorU32(Theme.Warning), mark);
        }
    }

    private List<PlateItem> FilteredItems(PlatePart part)
    {
        var key = $"{part}|{filter}|{unlockedOnly}|{unlockEpoch}|{Loc.Language}";
        if (key == filteredKey) return filtered;

        filteredKey = key;
        filtered.Clear();
        if (part.AllowsNone() && filter.Length == 0) filtered.Add(NoneItem with { Name = Loc.NoneName(part) });
        foreach (var item in Catalog.Items(part))
        {
            if (filter.Length > 0 && !item.Name.Contains(filter, StringComparison.OrdinalIgnoreCase)) continue;
            if (unlockedOnly && !IsUnlocked(item.Condition)) continue;
            filtered.Add(item);
        }

        return filtered;
    }

    private void DrawShareAndApply()
    {
        if (ImGui.Button(Loc.T("Copy code") + "###copycode"))
        {
            ImGui.SetClipboardText(ShareCode());
            SetStatus(Loc.T("Plate code copied to the clipboard."));
        }

        Tooltip(Loc.T("A short code anyone can import here or on the website."));

        ImGui.SameLine();
        if (ImGui.Button(Loc.T("Copy link") + "###copylink"))
        {
            ImGui.SetClipboardText(Website.PlateLink(ShareCode()));
            SetStatus(Loc.T("Link copied to the clipboard."));
        }

        Tooltip(Loc.T("Copies a link that opens this design on the website."));

        ImGui.SameLine();
        if (Theme.PrimaryButton(Loc.T("Apply to Edit Plate window") + "###apply"))
            helper.Apply(design, () => SetStatus(Loc.T("Loaded into the Edit Plate window. Check the preview in game, then press Save there.")));
        Tooltip(Loc.T("Loads this design into the game's Edit Plate window. Nothing is saved until you press Save there."));

        ImGui.Spacing();
        DrawPortraitCopy();
    }

    private void DrawPortraitCopy()
    {
        if (ImGui.Button(Loc.T("Copy portrait code") + "###copyportrait"))
            CopyPortrait();
        Tooltip(Loc.T("Copies your plate's portrait (pose, expression, camera, lighting, background, frame and decoration)\nas a portrait preset code. Paste it on the website's Portrait tab, or in the game's Edit Portrait window."));
    }

    private void CopyPortrait()
    {
        try
        {
            var preset = GameInterop.ReadOwnPortraitPreset();
            if (preset == null)
            {
                plugin.Notice.Show(Loc.T("Your plate's portrait is not loaded yet (or the plate has no portrait). Try again in a moment."));
                return;
            }

            ImGui.SetClipboardText(PortraitCodes.EncodePreset(preset));
            SetStatus(Loc.T("Portrait copied as a preset code. Paste it on the website's Portrait tab or in the game's Edit Portrait window."));
        }
        catch (Exception ex)
        {
            Plugin.Log.Error(ex, "Copying the portrait failed");
            plugin.Notice.Show(Loc.T("Copying the portrait failed. See /xllog for details."));
        }
    }

    private string ShareCode()
    {
        var shared = design.Clone();
        if (shared.Name == Loc.T("Untitled plate")) shared.Name = string.Empty;
        return PlateCode.Encode(shared);
    }

    private void SetStatus(string message) => status = message;

    private static void Tooltip(string text)
    {
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            ImGui.SetTooltip(text);
    }

    private void WithDiscardCheck(Action action)
    {
        if (!IsDirty)
        {
            action();
            return;
        }

        pendingAction = action;
        openDiscardPopup = true;
    }

    private void DrawDiscardPopup()
    {
        var title = Loc.T("Discard changes?") + "###xivglamDiscard";
        if (openDiscardPopup)
        {
            ImGui.OpenPopup(title);
            openDiscardPopup = false;
        }

        var open = true;
        if (!ImGui.BeginPopupModal(title, ref open, ImGuiWindowFlags.AlwaysAutoResize)) return;
        ImGui.TextUnformatted(Loc.T("The design you are editing has changes that are not saved."));
        ImGui.Spacing();
        if (Theme.PrimaryButton(Loc.T("Discard changes") + "###discard"))
        {
            var action = pendingAction;
            pendingAction = null;
            ImGui.CloseCurrentPopup();
            action?.Invoke();
        }

        ImGui.SameLine();
        if (ImGui.Button(Loc.T("Keep editing") + "###keep"))
        {
            pendingAction = null;
            ImGui.CloseCurrentPopup();
        }

        ImGui.EndPopup();
    }

    private void RefreshUnlockCache()
    {
        if ((DateTime.UtcNow - unlockCacheTime).TotalSeconds < 5) return;
        unlockCacheTime = DateTime.UtcNow;
        unlockCache.Clear();
        unlockEpoch++;
    }

    private bool IsUnlocked(uint condition)
    {
        if (condition == 0) return true;
        if (unlockCache.TryGetValue(condition, out var unlocked)) return unlocked;
        unlocked = GameInterop.IsUnlocked(condition);
        unlockCache[condition] = unlocked;
        return unlocked;
    }
}
