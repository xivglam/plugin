using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Textures.TextureWraps;
using Lumina.Data.Files;
using Lumina.Excel.Sheets;

namespace Xivglam;

internal sealed class PortraitPictures : IDisposable
{
    public const float Shape = 512f / 840f;

    private const int Bgra32 = 87;

    private readonly Dictionary<Guid, Card> cards = [];
    private readonly ConcurrentDictionary<(uint Icon, int Width, int Height), Lazy<Picture?>> layers = new();
    private readonly SemaphoreSlim turns = new(2);
    private readonly CancellationTokenSource stop = new();

    private sealed class Card
    {
        public (int Width, int Height, string Code, int Version) For;
        public int Version;
        public Task<(IDalamudTextureWrap Texture, bool Taken)>? Coming;
        public IDalamudTextureWrap? Texture;
        public bool Taken;
    }

    public void Dispose()
    {
        stop.Cancel();
        Clear();
    }

    private static string Folder => Path.Combine(Plugin.PluginInterface.GetPluginConfigDirectory(), "portraits");

    private static string FileOf(Guid id) => Path.Combine(Folder, id.ToString("D") + ".png");

    public static bool Has(Guid id) => File.Exists(FileOf(id));

    public async Task<Picture?> Take()
    {
        if (PortraitEditor.Drawing() is not { } drawing) return null;
        using var texture = new GameTexture(drawing.View, drawing.Width, drawing.Height);
        var how = new TextureModificationArgs { DxgiFormat = Bgra32, MakeOpaque = true, Uv1 = drawing.Used };
        var (size, pixels) = await Plugin.TextureReadback.GetRawImageAsync(texture, how, true, stop.Token).ConfigureAwait(false);

        var row = size.Width * 4;
        if (size.DxgiFormat != Bgra32 || size.Pitch < row) throw new InvalidDataException($"The portrait came as {size}.");
        if (size.Pitch != row)
        {
            var rows = new byte[row * size.Height];
            for (var y = 0; y < size.Height; y++) pixels.AsSpan(y * size.Pitch, row).CopyTo(rows.AsSpan(y * row));
            pixels = rows;
        }

        return new Picture(size.Width, size.Height, pixels);
    }

    public static void Save(Guid id, Picture picture)
    {
        Directory.CreateDirectory(Folder);
        var file = FileOf(id);
        using (var stream = File.Create(file + ".new")) picture.SavePng(stream);
        File.Move(file + ".new", file, overwrite: true);
    }

    public static void Delete(Guid id) => File.Delete(FileOf(id));

    public (IDalamudTextureWrap? Texture, bool Taken) Show(SavedPortrait entry, PortraitCodes.Preset preset, int width, int height)
    {
        if (!cards.TryGetValue(entry.Id, out var card)) cards[entry.Id] = card = new Card();
        if (card.Coming is { IsCompleted: true } come)
        {
            card.Coming = null;
            if (come.IsCompletedSuccessfully)
            {
                card.Texture?.Dispose();
                (card.Texture, card.Taken) = come.Result;
            }
            else if (come.Exception is { } error) Plugin.Log.Error(error.GetBaseException(), "Showing the picture of a portrait preset failed");
        }

        var wanted = (width, height, entry.Code, card.Version);
        if (card.Coming == null && card.For != wanted)
        {
            card.For = wanted;
            card.Coming = Make(FileOf(entry.Id), Icons(preset), width, height);
        }

        return (card.Texture, card.Taken);
    }

    public void Changed(Guid id)
    {
        if (cards.TryGetValue(id, out var card)) card.Version++;
    }

    public void Clear()
    {
        foreach (var card in cards.Values)
        {
            card.Texture?.Dispose();
            card.Coming?.ContinueWith(come => come.Result.Texture.Dispose(), TaskContinuationOptions.OnlyOnRanToCompletion);
        }

        cards.Clear();
        layers.Clear();
    }

    private async Task<(IDalamudTextureWrap Texture, bool Taken)> Make(string file, (uint Background, uint Frame, uint Accent) icons, int width, int height)
    {
        await turns.WaitAsync(stop.Token).ConfigureAwait(false);
        try
        {
            return await Task.Run(async () =>
            {
                var own = Load(file);
                var below = own ?? Icon(icons.Background, false) ?? new Picture(1, 1, [30, 30, 30, 255]);
                var picture = below.Resize(width, height).Under(Layer(icons.Frame, width, height), Layer(icons.Accent, width, height));
                var texture = await Plugin.TextureProvider.CreateFromRawAsync(RawImageSpecification.Bgra32(width, height), picture.Pixels, "xivglam portrait preset", stop.Token).ConfigureAwait(false);
                return (texture, own != null);
            }, stop.Token).ConfigureAwait(false);
        }
        finally
        {
            turns.Release();
        }
    }

    private static Picture? Load(string file)
    {
        try
        {
            return File.Exists(file) ? Picture.LoadPng(File.ReadAllBytes(file)) : null;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            Plugin.Log.Warning(ex, "A portrait preset's picture cannot be read");
            return null;
        }
    }

    private Picture? Layer(uint icon, int width, int height)
        => layers.GetOrAdd((icon, width, height), key => new Lazy<Picture?>(() => Icon(key.Icon, false)?.Resize(key.Width, key.Height))).Value;

    private static (uint Background, uint Frame, uint Accent) Icons(PortraitCodes.Preset preset) => (
        (uint)(Plugin.DataManager.GetExcelSheet<BannerBg>().GetRowOrDefault(preset.BannerBg)?.Image ?? 0),
        (uint)(Plugin.DataManager.GetExcelSheet<BannerFrame>().GetRowOrDefault(preset.BannerFrame)?.Image ?? 0),
        (uint)(Plugin.DataManager.GetExcelSheet<BannerDecoration>().GetRowOrDefault(preset.BannerDecoration)?.Image ?? 0));

    private static Picture? Icon(uint icon, bool fine)
    {
        if (icon == 0 || !Plugin.TextureProvider.TryGetIconPath(new GameIconLookup(icon, false, fine), out var path)) return null;
        var file = Plugin.DataManager.GetFile<TexFile>(path);
        return file == null ? null : new Picture(file.Header.Width, file.Header.Height, file.ImageData);
    }

    public async Task Copy(SavedPortrait entry, PortraitCodes.Preset preset, bool withFrame, bool withAccent)
    {
        var (file, name, icons) = (FileOf(entry.Id), FileName(entry.Name), Icons(preset));
        var picture = await Task.Run(() =>
        {
            var own = Picture.LoadPng(File.ReadAllBytes(file));
            return own.Resize(own.Width, (int)MathF.Round(own.Width / Shape))
                .Under(withFrame ? Icon(icons.Frame, true) : null, withAccent ? Icon(icons.Accent, true) : null);
        }, stop.Token).ConfigureAwait(false);
        var texture = await Plugin.TextureProvider.CreateFromRawAsync(RawImageSpecification.Bgra32(picture.Width, picture.Height), picture.Pixels, "xivglam portrait", stop.Token).ConfigureAwait(false);
        await Plugin.TextureReadback.CopyToClipboardAsync(texture, name, false, stop.Token).ConfigureAwait(false);
    }

    private static string FileName(string name)
    {
        var plain = string.Concat(name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c)).Trim(' ', '.');
        return plain.Length > 0 ? plain : "portrait";
    }

    private sealed class GameTexture : IDalamudTextureWrap
    {
        private nint view;

        public GameTexture(nint view, int width, int height)
        {
            Marshal.AddRef(view);
            (this.view, Width, Height) = (view, width, height);
        }

        public ImTextureID Handle => new(view);

        public int Width { get; }

        public int Height { get; }

        public void Dispose()
        {
            if (view != 0) Marshal.Release(view);
            view = 0;
        }
    }
}
