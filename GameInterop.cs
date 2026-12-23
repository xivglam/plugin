using System;
using System.Collections.Generic;
using System.Numerics;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Component.Exd;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace Xivglam;

public sealed class ApplyReport
{
    public bool EditorOpen;
    public PlateDesign Expected = new();
    public readonly List<string> SkippedLocked = [];
    public readonly List<string> SkippedUnknown = [];
}

public readonly record struct EditWindow(Vector2 Min, Vector2 Max, float Scale)
{
    private static readonly Vector2 FreeTopLeft = new(5.5f, 5.5f);
    private static readonly Vector2 FreeBottomRight = new(5.5f, 13.5f);

    internal static unsafe EditWindow Of(AtkUnitBase* addon)
    {
        var position = new Vector2(addon->X, addon->Y);
        var size = new Vector2(addon->RootNode->Width, addon->RootNode->Height) * addon->Scale;
        return new EditWindow(position + FreeTopLeft * addon->Scale, position + size - FreeBottomRight * addon->Scale, addon->Scale);
    }
}

public sealed class PlateEditorSnapshot
{
    public EditWindow Window;
    public PlateDesign Current = new();
    public PlateDesign Opened = new();
}

internal static unsafe class GameInterop
{
    private const string DesignAddonName = "CharaCardDesignSetting";
    private const int PickPart = 0, PortraitOnTheRight = 1, PortraitOnTheLeft = 2;

    public static PlateEditorSnapshot? ReadPlateEditor(Catalog catalog)
    {
        var addon = DesignAddon();
        var storage = OwnPlate();
        if (addon == null || storage == null) return null;
        return new PlateEditorSnapshot
        {
            Window = EditWindow.Of(addon),
            Current = ToDesign(storage->PlateDesign, storage->InvertPortraitPlacement, catalog),
            Opened = ToDesign(storage->BackupPlateDesign, storage->BackupInvertPortraitPlacement, catalog),
        };
    }

    private static PlateDesign ToDesign(in AgentCharaCard.PlateDesign plate, bool portraitLeft, Catalog catalog)
    {
        var design = new PlateDesign
        {
            Base = plate.BasePlate,
            Top = plate.TopBorder,
            Bottom = plate.BottomBorder,
            PortraitLeft = portraitLeft,
        };

        var decorations = plate.Decorations;
        for (var i = 0; i < Math.Min(plate.NumDecorations, decorations.Length); i++)
        {
            var id = decorations[i];
            if (id != 0 && catalog.TryGetDecorationPart(id, out var part))
                design[part] = id;
        }

        return design;
    }

    private static AtkUnitBase* DesignAddon()
    {
        var manager = RaptureAtkUnitManager.Instance();
        if (manager == null) return null;
        var addon = manager->GetAddonByName(DesignAddonName);
        return addon != null && addon->IsVisible && addon->IsReady && addon->RootNode != null ? addon : null;
    }

    public static bool IsUnlocked(uint condition)
    {
        if (condition == 0) return true;
        var row = ExdModule.GetBannerConditionByIndex(condition);
        return row != null && ExdModule.GetBannerConditionUnlockState(row) == 0;
    }

    public static ApplyReport Apply(PlateDesign design, Catalog catalog)
    {
        var report = new ApplyReport();
        var addon = DesignAddon();
        if (addon == null || ReadPlateEditor(catalog) is not { } window) return report;
        report.EditorOpen = true;
        report.Expected = window.Current.Clone();
        foreach (var part in PlateParts.All)
        {
            var id = design[part];
            var item = catalog.Find(part, id);
            if (id == 0 && !part.AllowsNone()) continue;
            if (id != 0 && item == null)
            {
                report.SkippedUnknown.Add($"{part.Label()} #{id}");
                continue;
            }

            if (item != null && !IsUnlocked(item.Condition))
            {
                report.SkippedLocked.Add($"{part.Label()}: {item.Name}");
                continue;
            }

            Choose(addon, part, id);
            report.Expected[part] = id;
        }

        addon->FireCallbackInt(design.PortraitLeft ? PortraitOnTheLeft : PortraitOnTheRight);
        report.Expected.PortraitLeft = design.PortraitLeft;
        return report;
    }

    private static int NumberInWindow(PlatePart part) => (int)part + 1;

    private static void Choose(AtkUnitBase* addon, PlatePart part, uint id)
    {
        var values = stackalloc AtkValue[3];
        values[0].SetInt(PickPart);
        values[1].SetInt(NumberInWindow(part));
        values[2].SetInt((int)id);
        addon->FireCallback(3, values);
    }

    private static AgentCharaCard.Storage* OwnPlate()
    {
        var agent = AgentCharaCard.Instance();
        if (agent == null || !agent->IsAgentActive()) return null;
        var storage = agent->Data;
        return storage != null && storage->CanEdit ? storage : null;
    }

    public static PlateContents? ReadOwnPlateContents()
    {
        var storage = OwnPlate();
        if (storage == null) return null;

        var contents = new PlateContents
        {
            Name = PlateTexts.PlayerText(storage->Name.AsSpan()),
            FreeCompany = PlateTexts.PlayerText(storage->FreeCompany.AsSpan()),
            Comment = PlateTexts.PlayerText(storage->SearchComment.AsSpan()),
            Weekdays = storage->ActiveHoursWeekdays,
            Weekends = storage->ActiveHoursWeekends,
        };
        if (contents.Name.Length == 0) return null;

        PlateTexts.Fill(contents, new PlateValues
        {
            WorldId = storage->WorldId,
            JobId = storage->PreferredClassJobId != 0 ? storage->PreferredClassJobId : storage->ClassJobId,
            Level = storage->Level,
            TitleId = storage->TitleId,
            Female = storage->Sex == 1,
            Company = storage->GrandCompany,
            Rank = storage->GcRank,
        });

        var styles = storage->PlayStyles;
        var count = Math.Min(storage->NumPlayStyles, styles.Length);
        for (var i = 0; i < count; i++)
        {
            var icon = PlateTexts.PlayStyleIcon(styles[i]);
            if (icon != 0) contents.PlayStyleIcons.Add(icon);
        }

        return contents;
    }

    public static PlatePortrait ReadOwnPortrait()
    {
        var storage = OwnPlate();
        if (storage == null || storage->PortraitTexture == null) return default;
        return new PlatePortrait((nint)storage->PortraitTexture->D3D11ShaderResourceView, storage->BannerFrameIconId, storage->BannerDecorationIconId);
    }

    public static PortraitCodes.Preset? ReadOwnPortraitPreset()
    {
        var storage = OwnPlate();
        if (storage == null || storage->IsNotCreated) return null;

        var data = storage->PortraitData;
        if (data.BannerTimeline == 0) return null;

        var one = (Half)1f;
        return new PortraitCodes.Preset
        {
            CameraPosition = [data.CameraPosition.X, data.CameraPosition.Y, data.CameraPosition.Z, one],
            CameraTarget = [data.CameraTarget.X, data.CameraTarget.Y, data.CameraTarget.Z, one],
            ImageRotation = data.ImageRotation,
            CameraZoom = data.CameraZoom,
            BannerTimeline = data.BannerTimeline,
            AnimationProgress = data.AnimationProgress,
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
            BannerBg = data.BannerBg != 0 ? data.BannerBg : storage->BannerBg,
            BannerFrame = storage->BannerFrame,
            BannerDecoration = storage->BannerDecoration,
        };
    }
}
