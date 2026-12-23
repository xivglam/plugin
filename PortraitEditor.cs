using System;
using System.Collections.Generic;
using System.Numerics;
using FFXIVClientStructs.FFXIV.Client.Graphics.Render;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Client.UI.Misc;
using FFXIVClientStructs.FFXIV.Component.GUI;
using HalfVector4 = FFXIVClientStructs.FFXIV.Common.Math.HalfVector4;

namespace Xivglam;

[Flags]
public enum PortraitParts
{
    None = 0,
    Background = 1,
    Frame = 2,
    Accent = 4,
    Pose = 8,
    Expression = 16,
    Camera = 32,
    Lighting = 64,
    Gaze = 128,
    All = 255,
}

public sealed class PortraitApplyReport
{
    public bool EditorReady;
    public PortraitParts Applied;
    public readonly List<string> Skipped = [];
}

public sealed record PortraitEditorWindow(EditWindow Window, (Vector2 Min, Vector2 Max)? Preview, bool ForPlate, int GearSetNumber, string GearSetName, bool Busy);

internal static unsafe class PortraitEditor
{
    public const string AddonName = "BannerEditor";

    private const float PoseTimeStep = 0.001f;

    public static void Run(Action action, Action<Exception>? failed = null) => Plugin.Framework.RunOnTick(() =>
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            Plugin.Log.Error(ex, "Portrait Helper: a game call failed");
            failed?.Invoke(ex);
        }
    });

    private static AgentBannerEditorState* State()
    {
        var agent = AgentBannerEditor.Instance();
        if (agent == null || !agent->IsAgentActive()) return null;
        var state = agent->EditorState;
        return state != null && state->CharaView != null && state->AgentBannerEditor != null ? state : null;
    }

    private static AddonBannerEditor* Addon()
    {
        var manager = RaptureAtkUnitManager.Instance();
        if (manager == null) return null;
        var addon = (AddonBannerEditor*)manager->GetAddonByName(AddonName);
        return addon != null && addon->AtkUnitBase.IsVisible && addon->AtkUnitBase.IsReady ? addon : null;
    }

    private static bool TryGet(out AgentBannerEditorState* state, out AddonBannerEditor* addon, out CharaViewPortrait* view)
    {
        state = State();
        addon = state != null ? Addon() : null;
        view = state != null ? state->CharaView : null;
        return addon != null && view->CharaViewPortraitCharacterLoaded;
    }

    public static PortraitEditorWindow? ReadWindow()
    {
        var state = State();
        var addon = state != null ? Addon() : null;
        if (addon == null || addon->AtkUnitBase.RootNode == null) return null;

        var (number, name) = (0, string.Empty);
        var gearsets = RaptureGearsetModule.Instance();
        if (state->OpenerEnabledGearsetIndex is >= 0 and < 100 && gearsets != null)
        {
            var id = gearsets->ResolveIdFromEnabledIndex((byte)state->OpenerEnabledGearsetIndex);
            if (gearsets->IsValidGearset(id)) (number, name) = (id + 1, gearsets->GetGearset(id)->NameString);
        }

        return new PortraitEditorWindow(EditWindow.Of(&addon->AtkUnitBase), PreviewOf(&addon->AtkUnitBase),
            state->OpenType == AgentBannerEditorState.EditorOpenType.AdventurerPlate, number, name,
            state->CloseDialogAddonId != 0 || addon->AtkUnitBase.NumBlockingAddons != 0);
    }

    private static (Vector2 Min, Vector2 Max)? PreviewOf(AtkUnitBase* addon)
    {
        foreach (var entry in addon->UldManager.Nodes)
        {
            var picture = entry.Value;
            if (picture == null || picture->GetAsAtkComponentPortrait() == null) continue;
            var place = Vector2.Zero;
            for (var node = picture; node != null && node != addon->RootNode; node = node->ParentNode) place += new Vector2(node->X, node->Y);
            var min = new Vector2(addon->X, addon->Y) + place * addon->Scale;
            return (min, min + new Vector2(picture->Width, picture->Height) * addon->Scale);
        }

        return null;
    }

    public static (nint View, int Width, int Height, Vector2 Used)? Drawing()
    {
        if (!TryGet(out _, out _, out var view)) return null;
        var targets = RenderTargetManager.Instance();
        var index = view->CharaView.ClientObjectIndex;
        var texture = targets != null && index < targets->CharaViewTextures.Length ? targets->GetCharaViewTexture(index) : null;
        if (texture == null || texture->D3D11ShaderResourceView == null || texture->ActualWidth == 0 || texture->ActualHeight == 0
            || texture->AllocatedWidth < texture->ActualWidth || texture->AllocatedHeight < texture->ActualHeight) return null;
        return ((nint)texture->D3D11ShaderResourceView, (int)texture->AllocatedWidth, (int)texture->AllocatedHeight,
            new Vector2((float)texture->ActualWidth / texture->AllocatedWidth, (float)texture->ActualHeight / texture->AllocatedHeight));
    }

    public static PortraitCodes.Preset? ReadOpened()
    {
        var state = State();
        if (state == null) return null;
        ref var entry = ref state->BannerEntry;
        var one = (Half)1f;
        return new PortraitCodes.Preset
        {
            CameraPosition = [entry.CameraPosition.X, entry.CameraPosition.Y, entry.CameraPosition.Z, one],
            CameraTarget = [entry.CameraTarget.X, entry.CameraTarget.Y, entry.CameraTarget.Z, one],
            ImageRotation = entry.ImageRotation,
            CameraZoom = entry.CameraZoom,
            BannerTimeline = entry.BannerTimeline,
            AnimationProgress = entry.AnimationProgress,
            Expression = entry.Expression,
            HeadDirection = [entry.HeadDirection.X, entry.HeadDirection.Y],
            EyeDirection = [entry.EyeDirection.X, entry.EyeDirection.Y],
            DirectionalLightingColorRed = entry.DirectionalLightingColorRed,
            DirectionalLightingColorGreen = entry.DirectionalLightingColorGreen,
            DirectionalLightingColorBlue = entry.DirectionalLightingColorBlue,
            DirectionalLightingBrightness = entry.DirectionalLightingBrightness,
            DirectionalLightingVerticalAngle = entry.DirectionalLightingVerticalAngle,
            DirectionalLightingHorizontalAngle = entry.DirectionalLightingHorizontalAngle,
            AmbientLightingColorRed = entry.AmbientLightingColorRed,
            AmbientLightingColorGreen = entry.AmbientLightingColorGreen,
            AmbientLightingColorBlue = entry.AmbientLightingColorBlue,
            AmbientLightingBrightness = entry.AmbientLightingBrightness,
            BannerBg = entry.BannerBg,
            BannerFrame = entry.BannerFrame,
            BannerDecoration = entry.BannerDecoration,
        };
    }

    public static PortraitCodes.Preset? Read(out bool complete)
    {
        complete = false;
        if (!TryGet(out var state, out _, out var view)) return null;

        var data = default(ExportedPortraitData);
        view->ExportPortraitData(&data);
        var time = data.AnimationProgress + PoseTimeStep;

        var character = data.AnimationProgress <= 0f ? view->CharaView.GetCharacter() : null;
        if (character != null) time = Math.Max(time, character->Timeline.BannerRequestStartTimestamp);
        complete = data.AnimationProgress > 0f || time <= PoseTimeStep;

        return new PortraitCodes.Preset
        {
            CameraPosition = [data.CameraPosition.X, data.CameraPosition.Y, data.CameraPosition.Z, data.CameraPosition.W],
            CameraTarget = [data.CameraTarget.X, data.CameraTarget.Y, data.CameraTarget.Z, data.CameraTarget.W],
            ImageRotation = data.ImageRotation,
            CameraZoom = data.CameraZoom,
            BannerTimeline = data.BannerTimeline,
            AnimationProgress = time,
            Expression = data.Expression,
            HeadDirection = [data.HeadDirection.X, data.HeadDirection.Y],
            EyeDirection = [data.EyeDirection.X, data.EyeDirection.Y],
            DirectionalLightingColorRed = data.DirectionalLightingColorRed,
            DirectionalLightingColorGreen = data.DirectionalLightingColorGreen,
            DirectionalLightingColorBlue = data.DirectionalLightingColorBlue,
            DirectionalLightingBrightness = data.DirectionalLightingBrightness,
            DirectionalLightingVerticalAngle = data.DirectionalLightingVerticalAngle,
            DirectionalLightingHorizontalAngle = data.DirectionalLightingHorizontalAngle,
            AmbientLightingColorRed = data.AmbientLightingColorRed,
            AmbientLightingColorGreen = data.AmbientLightingColorGreen,
            AmbientLightingColorBlue = data.AmbientLightingColorBlue,
            AmbientLightingBrightness = data.AmbientLightingBrightness,
            BannerBg = data.BannerBg,
            BannerFrame = state->BannerEntry.BannerFrame,
            BannerDecoration = state->BannerEntry.BannerDecoration,
        };
    }

    private enum Dropdown
    {
        Preset,
        Background,
        Frame,
        Accent,
        Pose,
        Expression,
    }

    private enum Availability
    {
        Available,
        NotUnlocked,
        OtherJob,
        Unknown,
    }

    private static int IndexOf(AgentBannerEditorState.Dataset* set, ushort rowId)
    {
        if (set->UnlockedEntries == null) return -1;
        for (var i = 0; i < set->UnlockedEntriesCount; i++)
        {
            var entry = set->UnlockedEntries[i];
            if (entry != null && entry->RowId == rowId) return i;
        }

        return -1;
    }

    private static Availability Check(AgentBannerEditorState.Dataset* set, ushort rowId, bool poses)
    {
        if (IndexOf(set, rowId) >= 0) return Availability.Available;
        if (set->UnsortedEntries != null)
        {
            for (var i = 0; i < set->UnsortedEntriesCount; i++)
            {
                if (set->UnsortedEntries[i].RowId != rowId) continue;
                return poses && !set->UnsortedEntries[i].ClassJobMatches ? Availability.OtherJob : Availability.NotUnlocked;
            }
        }

        return Availability.Unknown;
    }

    private static bool Allow(AgentBannerEditorState.Dataset* set, ushort rowId, string part, PortraitApplyReport report, bool poses = false)
    {
        var availability = Check(set, rowId, poses);
        if (availability == Availability.Available) return true;
        report.Skipped.Add(availability switch
        {
            Availability.NotUnlocked => Loc.T("{0} (not unlocked)", part),
            Availability.OtherJob => Loc.T("{0} (not for this class/job)", part),
            _ => Loc.T("{0} (not in this game version)", part),
        });
        return false;
    }

    private static PortraitParts Usable(AgentBannerEditorState* state, PortraitCodes.Preset preset, PortraitParts parts, PortraitApplyReport report)
    {
        void Keep(PortraitParts part, bool usable)
        {
            if (!usable) parts &= ~part;
        }

        if (parts.HasFlag(PortraitParts.Background)) Keep(PortraitParts.Background, preset.BannerBg != 0 && Allow(&state->Backgrounds, preset.BannerBg, Loc.T("Background"), report));
        if (parts.HasFlag(PortraitParts.Frame)) Keep(PortraitParts.Frame, preset.BannerFrame != 0 && Allow(&state->Frames, preset.BannerFrame, Loc.T("Frame"), report));
        if (parts.HasFlag(PortraitParts.Accent)) Keep(PortraitParts.Accent, preset.BannerDecoration != 0 && Allow(&state->Accents, preset.BannerDecoration, Loc.T("Portrait accent"), report));
        if (parts.HasFlag(PortraitParts.Pose)) Keep(PortraitParts.Pose, preset.BannerTimeline != 0 && Allow(&state->Poses, preset.BannerTimeline, Loc.T("Pose"), report, poses: true));
        if (parts.HasFlag(PortraitParts.Expression)) Keep(PortraitParts.Expression, preset.Expression == 0 || Allow(&state->Expressions, preset.Expression, Loc.T("Expression"), report));
        return parts;
    }

    public static IReadOnlyList<string> LeftOut(PortraitCodes.Preset preset)
    {
        var report = new PortraitApplyReport();
        var state = State();
        if (state != null) Usable(state, preset, PortraitParts.All, report);
        return report.Skipped;
    }

    public static PortraitApplyReport Apply(PortraitCodes.Preset preset, PortraitParts parts)
    {
        var report = new PortraitApplyReport();
        if (!TryGet(out var state, out var addon, out var view)) return report;
        report.EditorReady = true;
        report.Applied = parts = Usable(state, preset, parts, report);
        if (parts == PortraitParts.None) return report;
        ref var entry = ref state->BannerEntry;

        if (parts.HasFlag(PortraitParts.Background))
        {
            entry.BannerBg = preset.BannerBg;
            view->SetBackground(preset.BannerBg);
            ShowChoice(addon, Dropdown.Background, IndexOf(&state->Backgrounds, preset.BannerBg));
        }

        if (parts.HasFlag(PortraitParts.Frame))
        {
            state->SetFrame(preset.BannerFrame);
            ShowChoice(addon, Dropdown.Frame, IndexOf(&state->Frames, preset.BannerFrame));
        }

        if (parts.HasFlag(PortraitParts.Accent))
        {
            state->SetAccent(preset.BannerDecoration);
            ShowChoice(addon, Dropdown.Accent, IndexOf(&state->Accents, preset.BannerDecoration));
        }

        if (parts.HasFlag(PortraitParts.Pose))
        {
            entry.BannerTimeline = preset.BannerTimeline;
            view->SetPoseTimed(preset.BannerTimeline, float.IsFinite(preset.AnimationProgress) ? Math.Max(0f, preset.AnimationProgress) : 0f);
            view->ToggleAnimationPlayback(true);
            ShowChoice(addon, Dropdown.Pose, IndexOf(&state->Poses, preset.BannerTimeline));
            if (addon->PlayAnimationCheckbox != null) addon->PlayAnimationCheckbox->SetChecked(false);
        }

        if (parts.HasFlag(PortraitParts.Expression))
        {
            entry.Expression = preset.Expression;
            view->SetExpression(preset.Expression);
            ShowChoice(addon, Dropdown.Expression, IndexOf(&state->Expressions, preset.Expression));
        }

        if (parts.HasFlag(PortraitParts.Camera))
        {
            var (position, target) = (Point(preset.CameraPosition), Point(preset.CameraTarget));
            if ((position.X, position.Y, position.Z) == (target.X, target.Y, target.Z)) position.Z = (Half)1.5f;
            view->SetCameraPosition(&position, &target);
            view->SetCameraZoom((byte)Slide(addon->CameraZoomSlider, preset.CameraZoom));
            view->ImageRotation = (short)Slide(addon->ImageRotation, preset.ImageRotation);
            view->ApplyCameraPositions();
        }

        if (parts.HasFlag(PortraitParts.Lighting))
        {
            entry.DirectionalLightingColorRed = (byte)Slide(addon->DirectionalLightingColorRedSlider, preset.DirectionalLightingColorRed);
            entry.DirectionalLightingColorGreen = (byte)Slide(addon->DirectionalLightingColorGreenSlider, preset.DirectionalLightingColorGreen);
            entry.DirectionalLightingColorBlue = (byte)Slide(addon->DirectionalLightingColorBlueSlider, preset.DirectionalLightingColorBlue);
            entry.DirectionalLightingBrightness = (byte)Slide(addon->DirectionalLightingBrightnessSlider, preset.DirectionalLightingBrightness);
            entry.DirectionalLightingVerticalAngle = (short)Slide(addon->DirectionalLightingVerticalAngleSlider, preset.DirectionalLightingVerticalAngle);
            entry.DirectionalLightingHorizontalAngle = (short)Slide(addon->DirectionalLightingHorizontalAngleSlider, preset.DirectionalLightingHorizontalAngle);
            entry.AmbientLightingColorRed = (byte)Slide(addon->AmbientLightingColorRedSlider, preset.AmbientLightingColorRed);
            entry.AmbientLightingColorGreen = (byte)Slide(addon->AmbientLightingColorGreenSlider, preset.AmbientLightingColorGreen);
            entry.AmbientLightingColorBlue = (byte)Slide(addon->AmbientLightingColorBlueSlider, preset.AmbientLightingColorBlue);
            entry.AmbientLightingBrightness = (byte)Slide(addon->AmbientLightingBrightnessSlider, preset.AmbientLightingBrightness);
            view->SetDirectionalLightingColor(entry.DirectionalLightingColorRed, entry.DirectionalLightingColorGreen, entry.DirectionalLightingColorBlue);
            view->SetDirectionalLightingBrightness(entry.DirectionalLightingBrightness);
            view->SetDirectionalLightingAngle(entry.DirectionalLightingVerticalAngle, entry.DirectionalLightingHorizontalAngle);
            view->SetAmbientLightingColor(entry.AmbientLightingColorRed, entry.AmbientLightingColorGreen, entry.AmbientLightingColorBlue);
            view->SetAmbientLightingBrightness(entry.AmbientLightingBrightness);
        }

        if (parts.HasFlag(PortraitParts.Gaze))
        {
            view->SetHeadDirection((float)Number(preset.HeadDirection, 0), (float)Number(preset.HeadDirection, 1));
            view->SetEyeDirection((float)Number(preset.EyeDirection, 0), (float)Number(preset.EyeDirection, 1));
            if (addon->HeadFacingCameraCheckbox != null) addon->HeadFacingCameraCheckbox->SetChecked(false);
            if (addon->EyesFacingCameraCheckbox != null) addon->EyesFacingCameraCheckbox->SetChecked(false);
        }

        var design = state->GetPresetIndex(entry.BannerBg, entry.BannerFrame, entry.BannerDecoration);
        ShowChoice(addon, Dropdown.Preset, design >= 0 ? design : (int)state->Presets.UnlockedEntriesCount - 1);

        state->SetHasChanged(true);
        return report;
    }

    private static Half Number(Half[] values, int i) => i < values.Length && Half.IsFinite(values[i]) ? values[i] : Half.Zero;

    private static HalfVector4 Point(Half[] values) => new(Number(values, 0), Number(values, 1), Number(values, 2), Half.One);

    private static int Slide(AtkComponentSlider* slider, int value)
    {
        if (slider == null || slider->MaxValue <= slider->MinValue) return value;
        var kept = Math.Clamp(value, slider->MinValue, slider->MaxValue);
        slider->SetValue(kept, false);
        return kept;
    }

    private static void ShowChoice(AddonBannerEditor* addon, Dropdown which, int index)
    {
        var dropdown = addon->Dropdowns[(int)which].Dropdown;
        if (index < 0 || dropdown == null) return;
        if (which == Dropdown.Preset && dropdown->List != null) dropdown->List->SetItemCount((short)Math.Max(index + 1, addon->NumPresets - 1));
        dropdown->SelectItem(index);
    }
}
