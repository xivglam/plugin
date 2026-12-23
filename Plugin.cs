using System;
using System.Linq;
using Dalamud.Game.Command;
using Dalamud.Interface.GameFonts;
using Dalamud.Interface.ManagedFontAtlas;
using Dalamud.Interface.Windowing;
using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using Xivglam.Windows;

namespace Xivglam;

public sealed class Plugin : IDalamudPlugin
{
    [PluginService] internal static IDalamudPluginInterface PluginInterface { get; private set; } = null!;
    [PluginService] internal static ICommandManager CommandManager { get; private set; } = null!;
    [PluginService] internal static IDataManager DataManager { get; private set; } = null!;
    [PluginService] internal static ITextureProvider TextureProvider { get; private set; } = null!;
    [PluginService] internal static ITextureReadbackProvider TextureReadback { get; private set; } = null!;
    [PluginService] internal static IClientState ClientState { get; private set; } = null!;
    [PluginService] internal static IFramework Framework { get; private set; } = null!;
    [PluginService] internal static IChatGui ChatGui { get; private set; } = null!;
    [PluginService] internal static IPluginLog Log { get; private set; } = null!;
    [PluginService] internal static ISeStringEvaluator Evaluator { get; private set; } = null!;
    [PluginService] internal static IGameConfig GameConfig { get; private set; } = null!;

    private const string Command = "/xivglam";

    internal Configuration Configuration { get; }
    internal Catalog Catalog { get; }

    internal GameFonts Fonts { get; }

    internal CjkFont CjkFont { get; }

    internal Notice Notice { get; }

    internal bool IsEditing => plateHelper.Snapshot != null || portraitHelper.GameWindow != null;

    private readonly WindowSystem windowSystem = new("xivglam");
    private readonly PlateHelper plateHelper;
    private readonly PortraitHelper portraitHelper;

    public Plugin()
    {
        Configuration = PluginInterface.GetPluginConfig() as Configuration ?? new Configuration();
        Loc.Apply(Configuration.Language, PluginInterface.UiLanguage);
        Catalog = new Catalog(DataManager);
        Fonts = new GameFonts(PluginInterface.UiBuilder.FontAtlas);
        CjkFont = new CjkFont(PluginInterface.UiBuilder.FontAtlas);

        Notice = new Notice(this);
        windowSystem.AddWindow(Notice);
        plateHelper = new PlateHelper(this, windowSystem);
        portraitHelper = new PortraitHelper(this, windowSystem);

        AddCommands();
        Loc.Changed += OnTextsChanged;
        PluginInterface.LanguageChanged += OnDalamudLanguageChanged;

        PluginInterface.UiBuilder.Draw += Draw;
        PluginInterface.UiBuilder.OpenMainUi += PrintHelp;
    }

    public void Dispose()
    {
        PluginInterface.UiBuilder.Draw -= Draw;
        PluginInterface.UiBuilder.OpenMainUi -= PrintHelp;
        PluginInterface.LanguageChanged -= OnDalamudLanguageChanged;
        Loc.Changed -= OnTextsChanged;
        RemoveCommands();
        portraitHelper.Dispose();
        plateHelper.Dispose();
        windowSystem.RemoveAllWindows();
        Fonts.Dispose();
        CjkFont.Dispose();
    }

    private void Draw()
    {
        portraitHelper.DrawGrid();
        windowSystem.Draw();
    }

    private void ApplyLanguage() => Loc.Apply(Configuration.Language, PluginInterface.UiLanguage);

    private void OnDalamudLanguageChanged(string language) => ApplyLanguage();

    private void OnTextsChanged() => Framework.RunOnFrameworkThread(() =>
    {
        RemoveCommands();
        AddCommands();
    });

    private void AddCommands()
    {
        CommandManager.AddHandler(Command, new CommandInfo(OnCommand)
        {
            HelpMessage = Loc.Chat("Changes the language of xivglam. Add one of these: {0}. \"auto\" follows Dalamud's language.", LanguageWords),
        });
    }

    private static void RemoveCommands()
    {
        CommandManager.RemoveHandler(Command);
    }

    private static string LanguageWords => string.Join(", ", Loc.Languages.Select(l => l.Word).Append(Loc.AutomaticWord));

    private void OnCommand(string command, string arguments)
    {
        var word = arguments.Trim();
        if (word.Length == 0)
        {
            PrintHelp();
            return;
        }

        if (Loc.FindLanguage(word) is not { } language)
        {
            ChatGui.PrintError(Loc.Chat("xivglam does not know the language \"{0}\". Use one of these: {1}.", word, LanguageWords));
            return;
        }

        Configuration.Language = language;
        Configuration.Save();
        ApplyLanguage();
        ChatGui.Print(Loc.Chat("Language of xivglam: {0}.", ChosenLanguage));
    }

    private void PrintHelp()
    {
        ChatGui.Print(Loc.Chat("xivglam opens by itself: open the game's Edit Portrait or Edit Plate window."));
        ChatGui.Print(Loc.Chat("Language of xivglam: {0}.", ChosenLanguage) + " " + Loc.Chat("To change it, type {0} and one of these: {1}.", Command, LanguageWords));
    }

    private string ChosenLanguage => Configuration.Language.Length == 0 ? Loc.Chat("Automatic ({0})", Loc.ChatName(Loc.Language)) : Loc.ChatName(Loc.Language);
}

internal sealed class CjkFont : IDisposable
{
    private readonly IFontHandle handle;

    public CjkFont(IFontAtlas atlas)
    {
        var (chinese, korean) = Loc.CjkCharacters();
        handle = atlas.NewDelegateFontHandle(e => e.OnPreBuild(toolkit =>
        {
            var size = Plugin.PluginInterface.UiBuilder.DefaultFontSpec.SizePx;
            var font = toolkit.AddDalamudDefaultFont(-1f);
            void Attach(string characters, int fontNo)
            {
                if (characters.Length == 0) return;
                toolkit.AddDalamudAssetFont(Dalamud.DalamudAsset.NotoSansCjkRegular, new SafeFontConfig
                {
                    SizePx = size,
                    FontNo = fontNo,
                    MergeFont = font,
                    GlyphRanges = default(FluentGlyphRangeBuilder).With(characters).BuildExact(),
                });
            }

            Attach(chinese, 2);
            Attach(korean, 3);
        }));
    }

    public IDisposable Push() => handle.Push();

    public void Dispose() => handle.Dispose();
}

internal sealed class GameFonts : IDisposable
{
    public GameFonts(IFontAtlas atlas)
    {
        Axis = atlas.NewGameFontHandle(new GameFontStyle(GameFontFamilyAndSize.Axis12));
        Trump = atlas.NewGameFontHandle(new GameFontStyle(GameFontFamilyAndSize.TrumpGothic23));
        Jupiter = atlas.NewGameFontHandle(new GameFontStyle(GameFontFamilyAndSize.Jupiter23));
        Miedinger = atlas.NewGameFontHandle(new GameFontStyle(GameFontFamilyAndSize.MiedingerMid14));
    }

    public IFontHandle Axis { get; }

    public IFontHandle Trump { get; }

    public IFontHandle Jupiter { get; }

    public IFontHandle Miedinger { get; }

    public void Dispose()
    {
        Axis.Dispose();
        Trump.Dispose();
        Jupiter.Dispose();
        Miedinger.Dispose();
    }
}
