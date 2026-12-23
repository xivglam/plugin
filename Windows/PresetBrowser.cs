using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;

namespace Xivglam.Windows;

internal sealed class PresetBrowser : ThemedWindow
{
    private static readonly Vector2 Corner = new(3, 34);
    private const float Below = 5;
    private const float Top = 8;
    private const float TagsLeft = 7, TagsRight = 169;
    private const float LineLeft = 177;
    private const float PresetsLeft = 185, PresetsMargin = 9;
    private const float Gap = 4;
    private const int Columns = 3;

    private const string DragPreset = "xivglamPreset", DragTag = "xivglamTag";

    private readonly PortraitHelper helper;
    private readonly Dictionary<Guid, Known> known = [];
    private readonly HashSet<Guid> chosenTags = [];
    private ImRaii.StyleDisposable? style;
    private object? dragged;
    private Action? later;
    private bool toTop;
    private Question question;
    private bool ask;
    private object? about;
    private string answer = string.Empty;

    private enum Question
    {
        None,
        EditPreset,
        DeletePreset,
        CreateTag,
        RenameTag,
        DeleteTag,
    }

    private sealed record Known(string Code, PortraitCodes.Preset? Preset, IReadOnlyList<string> LeftOut);

    public PresetBrowser(PortraitHelper helper)
        : base("Portrait presets###xivglamPresetBrowser",
            ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoScrollWithMouse)
    {
        this.helper = helper;
        DisableWindowSounds = true;
        DisableFadeInFadeOut = true;
        AllowPinning = false;
        AllowClickthrough = false;
        AllowBackgroundBlur = false;
    }

    public Guid? Tag { get; private set; }

    private Configuration Config => helper.Config;

    public void ShowNewest() => toTop = true;

    public override void PreOpenCheck()
    {
        if (helper.GameWindow == null) IsOpen = false;
    }

    public override bool DrawConditions() => helper.GameWindow is { Busy: false };

    public override void OnOpen() => known.Clear();

    protected override Vector4 Ground => Theme.Raised;

    public override void PreDraw()
    {
        base.PreDraw();
        style = ImRaii.PushStyle(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        if (helper.GameWindow is not { Window: var game }) return;
        ImGui.SetNextWindowPos(ImGuiHelpers.MainViewport.Pos + game.Min + Corner * game.Scale);
        ImGui.SetNextWindowSize(game.Max - game.Min - new Vector2(Corner.X * 2, Corner.Y + Below) * game.Scale);
    }

    public override void PostDraw()
    {
        style?.Dispose();
        base.PostDraw();
    }

    public override void Draw()
    {
        style?.Dispose();
        if (helper.GameWindow is not { Window.Scale: var scale }) return;
        using var font = Loc.NeedsCjkFont ? helper.Owner.CjkFont.Push() : null;
        var size = ImGui.GetWindowSize();
        var corner = ImGui.GetWindowPos();

        ImGui.SetCursorPos(new Vector2(TagsLeft, Top) * scale);
        using (var tags = ImRaii.Child("tags", new Vector2((TagsRight - TagsLeft) * scale, size.Y - Top * scale)))
            if (tags) DrawTags();

        var line = MathF.Round(corner.X + LineLeft * scale);
        ImGui.GetWindowDrawList().AddLine(new Vector2(line, corner.Y), new Vector2(line, corner.Y + size.Y), Theme.U32(Theme.Line));

        ImGui.SetCursorPos(new Vector2(PresetsLeft, Top) * scale);
        using (var presets = ImRaii.Child("presets", new Vector2(size.X - (PresetsLeft + PresetsMargin) * scale, size.Y - Top * scale)))
            if (presets) DrawPresets(scale);

        later?.Invoke();
        later = null;
        if (!ImGui.IsMouseDown(ImGuiMouseButton.Left)) dragged = null;
        DrawQuestion(corner + size / 2);
    }

    private static void Heading(string text)
    {
        ImGui.TextDisabled(text);
        ImGui.Separator();
        ImGui.Dummy(new Vector2(0, ImGui.GetStyle().ItemSpacing.Y / 2));
    }

    private void DrawTags()
    {
        if (Tag is { } chosen && Config.PortraitTags.All(t => t.Id != chosen)) Tag = null;

        var right = ImGui.GetWindowPos().X + ImGui.GetWindowSize().X;
        var top = ImGui.GetCursorScreenPos();
        Heading(Loc.T("Tags"));
        var below = ImGui.GetCursorPos();

        var height = ImGui.GetTextLineHeight();
        ImGui.SetCursorScreenPos(new Vector2(right - height - 4, top.Y));
        if (ImGui.InvisibleButton("###newtag", new Vector2(height))) Ask(Question.CreateTag);
        Icons.Plus.Draw(ImGui.GetWindowDrawList(), (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) / 2, height, Theme.U32(ImGui.IsItemHovered() ? Theme.Text : Theme.Dim));
        PortraitHelper.Tooltip(Loc.T("Create tag"));

        ImGui.SetCursorPos(below);
        using var list = ImRaii.Child("list");
        if (!list) return;

        if (DrawTagRow("all", Icons.Tags, Loc.T("All"), Config.Portraits.Count, Tag == null)) Tag = null;
        using (var menu = ImRaii.ContextPopupItem("###allmenu"))
            if (menu) DrawTagMenu(null);

        foreach (var tag in Config.PortraitTags)
        {
            using var id = ImRaii.PushId(tag.Id.ToString());
            if (DrawTagRow("tag", Icons.Tag, tag.Name, Config.Portraits.Count(p => p.Tags.Contains(tag.Id)), Tag == tag.Id)) Tag = tag.Id;
            using (var menu = ImRaii.ContextPopupItem("###tagmenu"))
                if (menu) DrawTagMenu(tag);
            Drag(DragTag, tag, tag.Name);
            using var target = ImRaii.DragDropTarget();
            if (!target) continue;
            if (Dropped(DragPreset) is SavedPortrait preset) later = () => AddTag(preset, tag);
            else if (Dropped(DragTag) is PortraitTag other) later = () => Move(Config.PortraitTags, other, tag);
        }
    }

    private static bool DrawTagRow(string id, LineIcon icon, string name, int count, bool selected)
    {
        var height = ImGui.GetFrameHeight();
        var clicked = Theme.Row(id, selected, height);
        var (min, max) = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        var draw = ImGui.GetWindowDrawList();
        icon.Draw(draw, new Vector2(min.X + height * 0.6f, (min.Y + max.Y) / 2), ImGui.GetFontSize(), Theme.U32(selected ? Theme.AccentStrong : Theme.Dim));
        var text = $"{name} ({count})";
        var at = new Vector2(min.X + height * 1.15f, MathF.Round((min.Y + max.Y - ImGui.GetTextLineHeight()) / 2));
        draw.AddText(at, ImGui.GetColorU32(ImGuiCol.Text), text);
        if (at.X + ImGui.CalcTextSize(text).X > max.X) PortraitHelper.Tooltip(text);
        return clicked;
    }

    private void DrawTagMenu(PortraitTag? tag)
    {
        if (ImGui.MenuItem(Loc.T("Create tag") + "###create")) Ask(Question.CreateTag);
        if (tag == null) return;
        if (ImGui.MenuItem(Loc.T("Rename tag") + "###rename")) Ask(Question.RenameTag, tag, tag.Name);
        ImGui.Separator();
        if (ImGui.MenuItem(Loc.T("Delete tag") + "###delete")) Ask(Question.DeleteTag, tag);
    }

    public static void DrawTagBoxes(IReadOnlyList<PortraitTag> tags, HashSet<Guid> chosen)
    {
        if (tags.Count == 0) return;
        ImGui.Spacing();
        ImGui.TextDisabled(Loc.T("Tags"));
        var row = ImGui.GetFrameHeightWithSpacing();
        using var box = ImRaii.Child("tagboxes", new Vector2(240 * ImGuiHelpers.GlobalScale, row * MathF.Min(tags.Count, 6)));
        if (!box) return;
        foreach (var tag in tags)
        {
            var on = chosen.Contains(tag.Id);
            if (!Theme.Checkbox($"{tag.Name}###{tag.Id}", ref on)) continue;
            if (on) chosen.Add(tag.Id);
            else chosen.Remove(tag.Id);
        }
    }

    private void DrawPresets(float scale)
    {
        Heading(Loc.T("Presets"));
        using var list = ImRaii.Child("list");
        if (!list) return;
        if (toTop) ImGui.SetScrollY(0);
        toTop = false;

        var shown = Config.Portraits.Where(p => Tag == null || p.Tags.Contains(Tag.Value)).ToList();
        if (shown.Count == 0)
        {
            ImGui.PushTextWrapPos(0);
            ImGui.TextDisabled(Tag == null ? Loc.T("No presets saved yet.") : Loc.T("No presets with this tag yet. Drag one onto the tag to add it."));
            ImGui.PopTextWrapPos();
        }

        var gap = MathF.Round(Gap * scale);
        var start = ImGui.GetCursorPos() + new Vector2(gap * 2, 0);
        var room = ImGui.GetWindowSize().X - start.X - ImGui.GetStyle().ScrollbarSize - gap;
        var width = MathF.Floor((room - gap * (Columns - 1)) / Columns);
        var size = new Vector2(width, MathF.Round(width / PortraitPictures.Shape));
        for (var i = 0; i < shown.Count; i++)
        {
            ImGui.SetCursorPos(start + new Vector2(i % Columns, i / Columns) * (size + new Vector2(gap)));
            using var id = ImRaii.PushId(shown[i].Id.ToString());
            if (ImGui.IsRectVisible(size)) DrawPreset(shown[i], size);
            else ImGui.Dummy(size);
        }

        if (!ImGui.BeginPopupContextWindow("###presetsmenu", ImGuiPopupFlags.MouseButtonRight | ImGuiPopupFlags.NoOpenOverItems)) return;
        if (ImGui.MenuItem(Loc.T("Import code") + "###import")) helper.ImportCode(Tag);
        PortraitHelper.Tooltip(Loc.T("Adds a preset code, or a website link, from the clipboard to the presets."));
        ImGui.EndPopup();
    }

    private Known Read(SavedPortrait entry)
    {
        if (known.TryGetValue(entry.Id, out var before) && before.Code == entry.Code) return before;
        var preset = PortraitHelper.TryRead(entry.Code, out var read, out _) ? read : null;
        return known[entry.Id] = new Known(entry.Code, preset, preset == null ? [] : PortraitEditor.LeftOut(preset));
    }

    private void DrawPreset(SavedPortrait entry, Vector2 size)
    {
        var (_, preset, leftOut) = Read(entry);
        ImGui.InvisibleButton("###card", size);
        var (min, max) = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        var hovered = ImGui.IsItemHovered();
        var draw = ImGui.GetWindowDrawList();
        draw.AddRectFilled(min, max, Theme.U32(Theme.Inset), Theme.CardRadius);
        var taken = false;
        if (preset != null)
        {
            (var texture, taken) = helper.Pictures.Show(entry, preset, (int)size.X, (int)size.Y);
            if (texture != null) draw.AddImageRounded(texture.Handle, min, max, Vector2.Zero, Vector2.One, uint.MaxValue, Theme.CardRadius);
            if (texture != null && !taken) DrawChip(draw, Icons.Picture, (min + max) / 2, Theme.AccentStrong, 2.2f);
        }
        else Icons.Cross.Draw(draw, (min + max) / 2, ImGui.GetFontSize() * 2.4f, Theme.U32(Theme.Error));

        if (leftOut.Count > 0)
        {
            var sign = new Vector2(max.X, min.Y) + new Vector2(-1, 1) * ImGui.GetFrameHeight() * 0.75f;
            DrawChip(draw, Icons.Warning, sign, Theme.Warning, 1f);
        }

        if (hovered) draw.AddRectFilled(min, max, Theme.U32(Vector4.One with { W = 0.08f }), Theme.CardRadius);
        Theme.Frame(draw, min, max, hovered ? Theme.AccentStrong : Theme.Line, Theme.CardRadius);

        if (preset != null && hovered && ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left)) helper.Load(entry, preset);
        using (var menu = ImRaii.ContextPopupItem("###presetmenu"))
            if (menu) DrawPresetMenu(entry, preset, taken);

        Drag(DragPreset, entry, Name(entry));
        using (var target = ImRaii.DragDropTarget())
        {
            if (target.Success && Dropped(DragPreset) is SavedPortrait other) later = () => Move(Config.Portraits, other, entry);
        }

        if (hovered && dragged == null) DrawPresetTooltip(entry, preset, taken, leftOut);
    }

    private static void DrawChip(ImDrawListPtr draw, LineIcon icon, Vector2 centre, Vector4 colour, float size)
    {
        draw.AddCircleFilled(centre, ImGui.GetFontSize() * size * 0.85f, Theme.U32(Theme.Chip));
        icon.Draw(draw, centre - new Vector2(0, size), ImGui.GetFontSize() * size, Theme.U32(colour));
    }

    private void DrawPresetTooltip(SavedPortrait entry, PortraitCodes.Preset? preset, bool taken, IReadOnlyList<string> leftOut)
    {
        using var tooltip = ImRaii.Tooltip();
        ImGui.PushTextWrapPos(320 * ImGuiHelpers.GlobalScale);
        ImGui.TextUnformatted(Name(entry));
        var tags = string.Join(", ", Config.PortraitTags.Where(t => entry.Tags.Contains(t.Id)).Select(t => t.Name));
        if (tags.Length > 0) ImGui.TextDisabled(tags);
        if (preset == null) ImGui.TextColored(Theme.Error, Loc.T("This is not a portrait preset code."));
        else if (!taken) ImGui.TextDisabled(leftOut.Count == 0 ? Loc.T("No picture yet. It gets one when you load it.") : Loc.T("No picture yet."));
        if (leftOut.Count > 0) ImGui.TextColored(Theme.Warning, Loc.T("Would be skipped: {0}.", string.Join(", ", leftOut)));
        if (preset != null) ImGui.TextDisabled(Loc.T("Double click: load. Right click: more."));
        ImGui.PopTextWrapPos();
    }

    private void DrawPresetMenu(SavedPortrait entry, PortraitCodes.Preset? preset, bool taken)
    {
        using (ImRaii.Disabled(preset == null))
            if (ImGui.MenuItem(Loc.T("Load preset") + "###load") && preset != null) helper.Load(entry, preset);
        if (ImGui.MenuItem(Loc.T("Edit preset") + "###edit"))
        {
            chosenTags.Clear();
            chosenTags.UnionWith(entry.Tags);
            Ask(Question.EditPreset, entry, entry.Name);
        }

        if (ImGui.MenuItem(Loc.T("Export to clipboard") + "###export")) ImGui.SetClipboardText(entry.Code);
        if (ImGui.BeginMenu(Loc.T("Copy image") + "###image", preset != null && taken))
        {
            if (ImGui.MenuItem(Loc.T("Everything") + "###all")) helper.CopyImage(entry, preset!, true, true);
            if (ImGui.MenuItem(Loc.T("Without frame") + "###noframe")) helper.CopyImage(entry, preset!, false, true);
            if (ImGui.MenuItem(Loc.T("Without accent") + "###noaccent")) helper.CopyImage(entry, preset!, true, false);
            if (ImGui.MenuItem(Loc.T("Without frame and accent") + "###neither")) helper.CopyImage(entry, preset!, false, false);
            ImGui.EndMenu();
        }

        ImGui.Separator();
        if (ImGui.MenuItem(Loc.T("Delete preset") + "###delete")) Ask(Question.DeletePreset, entry);
    }

    private static string Name(SavedPortrait entry) => entry.Name.Length > 0 ? entry.Name : Loc.T("Untitled portrait");

    private void Drag(string kind, object what, string name)
    {
        using var source = ImRaii.DragDropSource();
        if (!source) return;
        ImGui.SetDragDropPayload(kind, [1], ImGuiCond.None);
        dragged = what;
        ImGui.TextUnformatted(name);
    }

    private object? Dropped(string kind)
    {
        var payload = ImGui.AcceptDragDropPayload(kind);
        return !payload.IsNull && payload.IsDelivery() ? dragged : null;
    }

    private void AddTag(SavedPortrait preset, PortraitTag tag)
    {
        if (preset.Tags.Contains(tag.Id)) return;
        preset.Tags.Add(tag.Id);
        Config.Save();
    }

    private void Move<T>(List<T> list, T entry, T place)
    {
        var (from, to) = (list.IndexOf(entry), list.IndexOf(place));
        if (from < 0 || to < 0 || from == to) return;
        list.RemoveAt(from);
        list.Insert(to, entry);
        Config.Save();
    }

    private void Ask(Question what, object? whom = null, string start = "")
    {
        (question, about, answer, ask) = (what, whom, start, true);
    }

    private void DrawQuestion(Vector2 centre)
    {
        if (question == Question.None) return;
        var title = (question switch
        {
            Question.EditPreset => Loc.T("Edit preset"),
            Question.DeletePreset => Loc.T("Delete preset"),
            Question.CreateTag => Loc.T("Create tag"),
            Question.RenameTag => Loc.T("Rename tag"),
            _ => Loc.T("Delete tag"),
        }) + "###xivglamPresetQuestion";
        if (ask) ImGui.OpenPopup(title);
        ask = false;

        ImGui.SetNextWindowPos(centre, ImGuiCond.Always, new Vector2(0.5f, 0.5f));
        var open = true;
        using var window = ImRaii.PopupModal(title, ref open, ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoSavedSettings);
        if (!window)
        {
            question = Question.None;
            return;
        }

        var deletes = question is Question.DeletePreset or Question.DeleteTag;
        bool done;
        if (deletes)
        {
            ImGui.PushTextWrapPos(300 * ImGuiHelpers.GlobalScale);
            ImGui.TextUnformatted(about switch
            {
                SavedPortrait entry => Loc.T("Delete \"{0}\" and its picture? This cannot be undone.", Name(entry)),
                PortraitTag tag => Loc.T("Delete the tag \"{0}\"? Its presets stay.", tag.Name),
                _ => string.Empty,
            });
            ImGui.PopTextWrapPos();
            done = false;
        }
        else
        {
            if (ImGui.IsWindowAppearing()) ImGui.SetKeyboardFocusHere();
            ImGui.SetNextItemWidth(240 * ImGuiHelpers.GlobalScale);
            done = ImGui.InputTextWithHint("###answer", Loc.T("Name"), ref answer, 60, ImGuiInputTextFlags.EnterReturnsTrue | ImGuiInputTextFlags.AutoSelectAll);
            if (question == Question.EditPreset) DrawTagBoxes(Config.PortraitTags, chosenTags);
        }

        ImGui.Spacing();
        var nameless = !deletes && answer.Trim().Length == 0;
        var width = new Vector2(100 * ImGuiHelpers.GlobalScale, 0);
        using (ImRaii.Disabled(nameless))
            done |= Theme.PrimaryButton((deletes ? Loc.T("Delete") : Loc.T("Save")) + "###yes", width);
        ImGui.SameLine();
        if (ImGui.Button(Loc.T("Cancel") + "###no", width)) ImGui.CloseCurrentPopup();
        if (!done || nameless) return;
        Answer();
        ImGui.CloseCurrentPopup();
    }

    private void Answer()
    {
        var name = answer.Trim();
        switch (question, about)
        {
            case (Question.EditPreset, SavedPortrait entry):
                entry.Name = name;
                entry.Tags = [.. Config.PortraitTags.Where(t => chosenTags.Contains(t.Id)).Select(t => t.Id)];
                entry.Updated = DateTime.UtcNow;
                break;
            case (Question.DeletePreset, SavedPortrait entry):
                helper.DeletePreset(entry);
                return;
            case (Question.CreateTag, _):
                Config.PortraitTags.Add(new PortraitTag { Id = Guid.NewGuid(), Name = name });
                break;
            case (Question.RenameTag, PortraitTag tag):
                tag.Name = name;
                break;
            case (Question.DeleteTag, PortraitTag tag):
                foreach (var preset in Config.Portraits) preset.Tags.Remove(tag.Id);
                Config.PortraitTags.Remove(tag);
                break;
        }

        Config.Save();
    }
}
