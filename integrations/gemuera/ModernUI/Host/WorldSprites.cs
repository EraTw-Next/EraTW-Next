#nullable enable
using System;
using System.Collections.Generic;
using EraTW.Next.GEmuera;
using Godot;
using MinorShift.Emuera.Content;
using Layer = MinorShift.Emuera.GameView.EmueraConsole.ClientBackGroundImage;

// A board is a game-authored sprite surface. Only committed immutable layer
// identities are accepted. No console, control-tree scraping or second VM clock.
internal sealed class WorldSprites : IDisposable
{
    private readonly HashSet<SpriteManager.TextureInfo> _pins = [];
    private readonly Dictionary<GraphicsImage, (long Revision, ImageTexture Texture)> _graphics = [];

    public void Dispose()
    {
        foreach (var info in _pins) SpriteManager.UnpinTextureInfo(info);
        _pins.Clear();
        _graphics.Clear();
    }

    private Texture2D? Texture(AbstractImage source)
    {
        if (source is GraphicsImage graphic)
        {
            if (_graphics.TryGetValue(graphic, out var cached) && graphic.DisplayRevision == cached.Revision)
                return cached.Texture;
            if (!graphic.TryCreateDisplaySnapshot(16, out var image, out var revision, out _)) return null;
            using (image)
            {
                var texture = ImageTexture.CreateFromImage(image);
                _graphics[graphic] = (revision, texture);
                return texture;
            }
        }
        SpriteManager.TextureInfo? info;
        if (source.Bitmap is uEmuera.Drawing.BitmapTexture file)
        {
            info = file.CachedTextureInfo;
            if (info == null) { file.RequestTextureInfoAsync(); return null; }
        }
        else if (source.Bitmap is { } bitmap)
            info = SpriteManager.GetTextureInfo(bitmap.path, bitmap.path);
        else return null;
        if (info == null || info.IsPlaceholder || info.IsDisposed) return null;
        if (_pins.Add(info)) SpriteManager.PinTextureInfo(info);
        return info.texture;
    }

    public bool TryIcon(object token, out Texture2D? texture)
    {
        texture = null;
        if (token is not ASpriteSingle single || single.BaseImage is not { } source) return false;
        if (Texture(source) is not { } image) return true;
        var r = single.SrcRectangle;
        texture = new AtlasTexture { Atlas = image, Region = new Rect2(r.X, r.Y, r.Width, r.Height) };
        return true;
    }

    public bool Draw(NativePrimitiveSurface board, Control surface, out bool moved)
    {
        moved = false;
        for (int i = 0; i < board.Layers.Length; ++i)
        {
            if (board.Layers[i] is not Layer { Img: { IsCreated: true } sprite } layer) return false;
            AbstractImage source;
            uEmuera.Drawing.Rectangle rect;
            uEmuera.Drawing.Point offset = default;
            if (sprite is ASpriteSingle single)
            {
                source = single.BaseImage;
                rect = single.SrcRectangle;
            }
            else if (sprite is not SpriteAnime anime ||
                !anime.GetCurrentFrameInfo(out source, out rect, out offset)) return false;
            if (Texture(source) is not { } image) return false;
            var draw = i < surface.GetChildCount() ? surface.GetChild<EmueraImage>(i)
                : new EmueraImage { MouseFilter = Control.MouseFilterEnum.Ignore };
            if (draw.GetParent() == null) surface.AddChild(draw);
            var basis = sprite.DestBaseSize;
            var size = new Vector2(layer.width == 0 ? basis.Width : Math.Abs(layer.width),
                layer.height == 0 ? basis.Height : Math.Abs(layer.height));
            if (basis.Width <= 0 || basis.Height <= 0 || size.X <= 0 || size.Y <= 0) return false;
            var scale = size / new Vector2(basis.Width, basis.Height);
            var start = sprite.DestBasePosition;
            var position = new Vector2(layer.x, layer.y);
            var local = new Vector2(start.X + offset.X, start.Y + offset.Y) * scale;
            var extent = new Vector2(Math.Abs(rect.Width), Math.Abs(rect.Height)) * scale;
            moved |= draw.Size != size || draw.Position != position || draw.DrawOffset != local || draw.DrawSize != extent;
            draw.Position = position;
            draw.Size = size;
            draw.DrawOffset = local;
            draw.DrawSize = extent;
            draw.SourceTexture = image;
            draw.SourceRegion = new Rect2(rect.X, rect.Y, rect.Width, rect.Height);
            draw.FlipX = layer.width < 0;
            draw.FlipY = layer.height < 0;
            draw.Modulate = new Color(1, 1, 1, layer.opacity);
        }
        return true;
    }
}
