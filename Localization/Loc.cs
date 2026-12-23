using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Dalamud.Game;
using Lumina.Excel.Sheets;

namespace Xivglam;

internal static partial class Loc
{
    public static readonly (string Code, string Word, string Name, string English)[] Languages =
    [
        ("en", "en", "English", "English"),
        ("ja", "ja", "日本語", "Japanese"),
        ("fr", "fr", "Français", "French"),
        ("de", "de", "Deutsch", "German"),
        ("zh", "zh", "中文（简体）", "Chinese (Simplified)"),
        ("ko", "ko", "한국어", "Korean"),
        ("pt-BR", "pt", "Português (Brasil)", "Portuguese (Brazil)"),
    ];

    public const string AutomaticWord = "auto";

    private static readonly Regex Placeholder = new(@"\{(\d+)\}", RegexOptions.CultureInvariant);
    private static readonly ConcurrentDictionary<string, string> GameTexts = new();
    private static readonly HashSet<string> Checked = [];
    private static Dictionary<string, string>? table;

    public static event System.Action? Changed;

    public static string Language { get; private set; } = "en";

    public static bool NeedsCjkFont => Language is "zh" or "ko";

    public static void Apply(string? configured, string? dalamudLanguage)
    {
        var language = string.IsNullOrEmpty(configured) ? FromDalamud(dalamudLanguage) : Normalise(configured);
        if (language == Language && table == TableFor(language)) return;

        Language = language;
        table = TableFor(language);
        GameTexts.Clear();
        Changed?.Invoke();
    }

    public static string FromDalamud(string? code)
    {
        var c = (code ?? string.Empty).Trim().ToLowerInvariant();
        if (c.StartsWith("pt")) return "pt-BR";
        if (c.StartsWith("zh") || c == "tw") return "zh";
        return c switch
        {
            "ja" or "fr" or "de" or "ko" => c,
            _ => "en",
        };
    }

    public static string? FindLanguage(string word)
    {
        bool Is(string other) => word.Equals(other, StringComparison.OrdinalIgnoreCase);
        if (Is(AutomaticWord) || Is("automatic")) return string.Empty;
        foreach (var (code, own, name, english) in Languages)
            if (Is(own) || Is(code) || Is(name) || Is(english)) return code;
        return word.ToLowerInvariant() switch
        {
            "jp" => "ja",
            "cn" or "chs" or "zh-cn" or "chinese" => "zh",
            "kr" => "ko",
            "br" or "portuguese" or "português" or "portugues" => "pt-BR",
            _ => null,
        };
    }

    public static string ChatName(string code)
    {
        var language = Languages.First(l => l.Code == code);
        return code is "zh" or "ko" && !ClientHasLanguage(code) ? language.English : language.Name;
    }

    public static string T(string english) => table != null && table.TryGetValue(english, out var text) ? text : english;

    public static string T(string english, params object?[] values) => Format(T(english), values);

    public static string Chat(string english, params object?[] values)
        => Format(NeedsCjkFont && !ClientHasLanguage(Language) ? english : T(english), values);

    public static string Format(string template, params object?[] values)
    {
        if (values.Length == 0 || template.IndexOf('{') < 0) return template;
        var result = new StringBuilder(template.Length + 32);
        for (var i = 0; i < template.Length; i++)
        {
            var end = template[i] == '{' ? template.IndexOf('}', i + 1) : -1;
            if (end > i + 1 && int.TryParse(template.AsSpan(i + 1, end - i - 1), NumberStyles.None, CultureInfo.InvariantCulture, out var index))
            {
                if (index < values.Length) result.Append(Convert.ToString(values[index], CultureInfo.CurrentCulture));
                else result.Append(template, i, end - i + 1);
                i = end;
                continue;
            }

            result.Append(template[i]);
        }

        return result.ToString();
    }

    public static string PartName(PlatePart part) => GameText(part switch
    {
        PlatePart.Base => 15021,
        PlatePart.Pattern => 15022,
        PlatePart.Backing => 15023,
        PlatePart.Top => 15024,
        PlatePart.Bottom => 15025,
        PlatePart.PortraitFrame => 15026,
        PlatePart.PlateFrame => 15027,
        _ => 15028,
    }, part.EnglishLabel());

    public static string Preset => GameText(15020, "Preset");

    public static string Custom => GameText(15042, "Custom");

    public static string Layout => GameText(15029, "Layout");

    public static string LayoutNormal => GameText(15030, "Normal");

    public static string LayoutMirrored => GameText(15031, "Mirrored");

    public static string Obtained => GameText(15052, "Obtained");

    public static string NoneName(PlatePart part)
    {
        var borders = part is PlatePart.Top or PlatePart.Bottom;
        return GameTexts.GetOrAdd(borders ? "none:header" : "none:decoration", _ =>
        {
            try
            {
                if (SheetLanguage() is { } language)
                {
                    var text = borders
                        ? Plugin.DataManager.GetExcelSheet<CharaCardHeader>(language).GetRowOrDefault(0)?.Name.ExtractText()
                        : Plugin.DataManager.GetExcelSheet<CharaCardDecoration>(language).GetRowOrDefault(0)?.Name.ExtractText();
                    if (!string.IsNullOrWhiteSpace(text)) return text.Trim();
                }
            }
            catch (Exception ex)
            {
                Plugin.Log.Debug(ex, "No game text for \"None\"");
            }

            return T("None");
        });
    }

    private static string GameText(uint row, string english) => GameTexts.GetOrAdd("addon:" + row, _ =>
    {
        try
        {
            if (SheetLanguage() is { } language
                && Plugin.DataManager.GetExcelSheet<Addon>(language).TryGetRow(row, out var addon))
            {
                var text = addon.Text.ExtractText().Trim();
                if (text.Length > 0) return text;
            }
        }
        catch (Exception ex)
        {
            Plugin.Log.Debug(ex, $"No game text for Addon row {row}");
        }

        return T(english);
    });

    private static ClientLanguage? SheetLanguage() => Language switch
    {
        "en" or "pt-BR" => ClientLanguage.English,
        "ja" => ClientLanguage.Japanese,
        "de" => ClientLanguage.German,
        "fr" => ClientLanguage.French,
        _ => ClientHasLanguage(Language) ? Plugin.ClientState.ClientLanguage : null,
    };

    private static bool ClientHasLanguage(string language)
    {
        var client = Plugin.ClientState.ClientLanguage.ToString();
        return language switch
        {
            "zh" => client.StartsWith("Chinese", StringComparison.OrdinalIgnoreCase),
            "ko" => client.StartsWith("Korean", StringComparison.OrdinalIgnoreCase),
            _ => false,
        };
    }

    private static string Normalise(string code) => Languages.Any(l => l.Code == code) ? code : FromDalamud(code);

    private static Dictionary<string, string>? TableFor(string language)
    {
        var found = language switch
        {
            "ja" => Ja,
            "fr" => Fr,
            "de" => De,
            "zh" => Zh,
            "ko" => Ko,
            "pt-BR" => PtBr,
            _ => null,
        };
        if (found != null) CheckOnce(language, found);
        return found;
    }

    private static void CheckOnce(string language, Dictionary<string, string> texts)
    {
        lock (Checked)
        {
            if (!Checked.Add(language)) return;
            foreach (var (english, text) in texts.ToList())
            {
                if (Placeholders(english) == Placeholders(text)) continue;
                texts.Remove(english);
                Plugin.Log.Warning($"[{language}] translation dropped, its placeholders differ: {english}");
            }
        }
    }

    private static string Placeholders(string text)
        => string.Join(",", Placeholder.Matches(text).Select(m => m.Groups[1].Value).Order(StringComparer.Ordinal));

    public static (string Chinese, string Korean) CjkCharacters()
    {
        static string Collect(IEnumerable<string> texts)
            => new(texts.SelectMany(t => t).Where(c => c > 0x7F && !char.IsSurrogate(c)).Distinct().Order().ToArray());

        return (Collect(Zh.Values), Collect(Ko.Values));
    }
}
