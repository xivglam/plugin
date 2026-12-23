using System;
using System.Collections.Generic;
using Dalamud.Game;
using Dalamud.Game.Text.Evaluator;
using Lumina.Excel.Sheets;
using Lumina.Text.ReadOnly;

namespace Xivglam;

public sealed class PlateContents
{
    public string Name = string.Empty;
    public string Title = string.Empty;
    public bool TitleAbove;
    public string World = string.Empty;
    public uint JobId;
    public string JobName = string.Empty;
    public string JobNote = string.Empty;
    public string LevelText = string.Empty;
    public uint RankIcon;
    public string RankName = string.Empty;
    public string FreeCompany = string.Empty;
    public uint Weekdays;
    public uint Weekends;
    public string WeekdaysLabel = string.Empty;
    public string WeekendsLabel = string.Empty;
    public string FirstHourLabel = string.Empty;
    public string SecondHourLabel = string.Empty;
    public readonly List<uint> PlayStyleIcons = [];
    public string Comment = string.Empty;
}

public readonly record struct PlatePortrait(nint Texture, uint FrameIcon, uint DecorationIcon);

public struct PlateValues
{
    public uint WorldId;
    public uint JobId;
    public int Level;
    public uint TitleId;
    public bool Female;
    public uint Company;
    public uint Rank;
}

internal static class PlateTexts
{
    public static void Fill(PlateContents contents, in PlateValues v)
    {
        var data = Plugin.DataManager;

        if (data.GetExcelSheet<World>().TryGetRow(v.WorldId, out var world))
        {
            var name = world.Name.ExtractText();
            contents.World = Template(15000, name, name, world.DataCenter.RowId);
        }

        contents.JobId = v.JobId;
        if (data.GetExcelSheet<ClassJob>().TryGetRow(v.JobId, out var job))
        {
            var localName = Template(2023, TitleCase(job.Name.ExtractText()), v.JobId);
            if (Plugin.ClientState.ClientLanguage == ClientLanguage.Japanese)
            {
                contents.JobName = job.NameEnglish.ExtractText();
                contents.JobNote = localName;
            }
            else
            {
                contents.JobName = localName;
            }
        }
        contents.LevelText = Template(15069, $"LEVEL {v.Level}", v.Level);

        if (v.TitleId != 0 && data.GetExcelSheet<Title>().TryGetRow(v.TitleId, out var title))
        {
            contents.Title = (v.Female ? title.Feminine : title.Masculine).ExtractText();
            contents.TitleAbove = title.IsPrefix;
        }

        if (v.Company is >= 1 and <= 3 && v.Rank != 0)
        {
            contents.RankIcon = 83300 + 50 * (v.Company - 1) + v.Rank;
            contents.RankName = Template(906, string.Empty, v.Company, v.Rank, v.Female ? 1u : 0u);
        }

        var addon = data.GetExcelSheet<Addon>();
        contents.WeekdaysLabel = addon.TryGetRow(15070, out var weekdays) ? weekdays.Text.ExtractText() : "Weekdays";
        contents.WeekendsLabel = addon.TryGetRow(15071, out var weekends) ? weekends.Text.ExtractText() : "Weekends";

        var minutes = LocalMinutes();
        if (TwelveHourClock())
        {
            contents.FirstHourLabel = Template(15072, $"12:{minutes:00} a.m.", 0, minutes, 2);
            contents.SecondHourLabel = Template(15072, $"12:{minutes:00} p.m.", 0, minutes, 3);
        }
        else
        {
            contents.FirstHourLabel = Template(15072, $"0:{minutes:00}", 0, minutes, 1);
            contents.SecondHourLabel = Template(15072, $"12:{minutes:00}", 12, minutes, 1);
        }
    }

    private static int LocalMinutes()
    {
        var minutes = (int)TimeZoneInfo.Local.GetUtcOffset(DateTime.UtcNow).TotalMinutes % 60;
        return minutes < 0 ? minutes + 60 : minutes;
    }

    public static string PlayerText(ReadOnlySpan<byte> bytes)
    {
        if (bytes.IsEmpty) return string.Empty;
        try
        {
            return Plugin.Evaluator.Evaluate(new ReadOnlySeStringSpan(bytes)).ExtractText();
        }
        catch
        {
            return new ReadOnlySeStringSpan(bytes).ExtractText();
        }
    }

    public static uint PlayStyleIcon(uint id) =>
        Plugin.DataManager.GetExcelSheet<CharaCardPlayStyle>().TryGetRow(id, out var row) ? (uint)row.Icon : 0;

    private static string Template(uint addonId, string fallback, params SeStringParameter[] parameters)
    {
        try
        {
            var text = Plugin.Evaluator.EvaluateFromAddon(addonId, parameters).ExtractText().Trim();
            return text.Length > 0 ? text : fallback;
        }
        catch
        {
            return fallback;
        }
    }

    private static bool TwelveHourClock()
    {
        uint mode = 0;
        try
        {
            if (!Plugin.GameConfig.UiConfig.TryGet("InfoSettingDispType", out mode))
                mode = 0;
        }
        catch
        {
            mode = 0;
        }

        return mode == 2 || (mode == 0 && Plugin.ClientState.ClientLanguage == ClientLanguage.English);
    }

    private static string TitleCase(string text)
    {
        var words = text.Split(' ');
        for (var i = 0; i < words.Length; i++)
            if (words[i].Length > 0) words[i] = char.ToUpperInvariant(words[i][0]) + words[i][1..];
        return string.Join(' ', words);
    }
}
