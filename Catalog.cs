using System;
using System.Collections.Generic;
using System.Linq;
using Dalamud.Plugin.Services;
using Lumina.Excel;
using Lumina.Excel.Sheets;

namespace Xivglam;

public sealed record PlateItem(uint Id, string Name, uint Icon, int Sort, uint Condition, byte Subtype, byte Font);

public sealed record PlatePreset(uint Id, string Name, int Sort, PlateDesign Design);

public sealed class Catalog
{
    private const int BorderSortColumn = 11;

    private readonly Dictionary<PlatePart, List<PlateItem>> lists = new();
    private readonly Dictionary<PlatePart, Dictionary<uint, PlateItem>> index = new();
    private readonly Dictionary<uint, PlatePart> decorationPart = new();

    public IReadOnlyList<PlatePreset> Presets { get; }

    public Catalog(IDataManager data)
    {
        static int BySort(PlateItem a, PlateItem b) => a.Sort != b.Sort ? a.Sort.CompareTo(b.Sort) : a.Id.CompareTo(b.Id);

        var bases = data.GetExcelSheet<CharaCardBase>()
            .Where(r => r.Image != 0 && r.SortKey != 0)
            .Select(r => new PlateItem(r.RowId, r.Name.ExtractText(), (uint)r.Image, r.SortKey, r.UnlockCondition.RowId, 0, r.FontColor))
            .ToList();
        bases.Sort(BySort);
        lists[PlatePart.Base] = bases;

        var places = BorderPlaces(data);
        int Place(uint id) => places.GetValueOrDefault(id, (int)id);
        var headers = data.GetExcelSheet<CharaCardHeader>().Where(r => r.RowId != 0 && !r.Name.IsEmpty).ToList();
        var tops = headers.Where(r => r.TopImage != 0)
            .Select(r => new PlateItem(r.RowId, r.Name.ExtractText(), (uint)r.TopImage, Place(r.RowId), r.UnlockCondition.RowId, 0, r.FontColor)).ToList();
        var bottoms = headers.Where(r => r.BottomImage != 0)
            .Select(r => new PlateItem(r.RowId, r.Name.ExtractText(), (uint)r.BottomImage, Place(r.RowId), r.UnlockCondition.RowId, 0, 0)).ToList();
        tops.Sort(BySort);
        bottoms.Sort(BySort);
        lists[PlatePart.Top] = tops;
        lists[PlatePart.Bottom] = bottoms;

        var decorations = data.GetExcelSheet<CharaCardDecoration>()
            .Where(r => r.RowId != 0 && r.SortKey != 0 && r.Image != 0)
            .ToList();
        foreach (var part in PlateParts.All)
        {
            var slot = part.DecorationSlot();
            if (slot == 0) continue;
            var items = decorations.Where(r => r.Component == slot)
                .Select(r => new PlateItem(r.RowId, r.Name.ExtractText(), (uint)r.Image, r.SortKey, r.UnlockCondition.RowId, r.Subtype, 0))
                .ToList();
            items.Sort(BySort);
            lists[part] = items;
            foreach (var item in items) decorationPart[item.Id] = part;
        }

        foreach (var (part, items) in lists)
            index[part] = items.ToDictionary(i => i.Id);

        Presets = data.GetExcelSheet<CharaCardDesignPreset>()
            .Where(r => r.RowId != 0 && r.BasePlate.RowId != 0)
            .Select(r => new PlatePreset(r.RowId, r.Name.ExtractText(), r.SortKey, new PlateDesign
            {
                Base = (ushort)r.BasePlate.RowId,
                Top = (byte)r.TopBorder.RowId,
                Bottom = (byte)r.BottomBorder.RowId,
                Backing = (ushort)r.Backing.RowId,
                Pattern = (ushort)r.PatternOverlay.RowId,
                PortraitFrame = (ushort)r.PortraitFrame.RowId,
                PlateFrame = (ushort)r.PlateFrame.RowId,
                Accent = (ushort)r.Accent.RowId,
            }))
            .OrderBy(p => p.Sort).ThenBy(p => p.Id)
            .ToList();
    }

    private static Dictionary<uint, int> BorderPlaces(IDataManager data)
    {
        try
        {
            return data.GetExcelSheet<RawRow>(name: nameof(CharaCardHeader)).ToDictionary(r => r.RowId, r => (int)r.ReadUInt16Column(BorderSortColumn));
        }
        catch (Exception ex)
        {
            Plugin.Log.Warning(ex, "The order of the plate borders cannot be read");
            return [];
        }
    }

    public IReadOnlyList<PlateItem> Items(PlatePart part) => lists[part];

    public PlateItem? Find(PlatePart part, uint id) => id != 0 && index[part].TryGetValue(id, out var item) ? item : null;

    public string NameOf(PlatePart part, uint id)
    {
        if (id == 0) return Loc.NoneName(part);
        return Find(part, id)?.Name ?? Loc.T("Unknown (#{0})", id);
    }

    public bool TryGetDecorationPart(uint id, out PlatePart part) => decorationPart.TryGetValue(id, out part);

    public PlateDesign DefaultDesign()
    {
        if (Presets.Count > 0) return Presets[0].Design.Clone();
        return new PlateDesign { Base = (ushort)(lists[PlatePart.Base].FirstOrDefault()?.Id ?? 0) };
    }
}
