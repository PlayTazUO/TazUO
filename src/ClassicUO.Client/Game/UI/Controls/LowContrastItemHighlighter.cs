#nullable enable

using System;
using System.Collections.Generic;
using ClassicUO.Assets;
using ClassicUO.Renderer;
using ClassicUO.Utility;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace ClassicUO.Game.UI.Controls;

/// <summary>
/// Flags items whose colours barely stand out from their container background and draws the
/// configured highlight around them. Detection results are cached by item appearance and
/// background luminance, so repeated calls per frame are cheap.
/// </summary>
internal static class LowContrastItemHighlighter
{
    private const ushort PARTIAL_HUE_FLAG = 0x8000;
    private const ushort SPECTRAL_HUE_FLAG = 0x4000;
    private const int OUTLINE_PADDING = 1;
    private const int CACHE_MAX_ENTRIES = 8192;
    private const byte MINIMUM_LEVEL = 1;
    private const byte MAXIMUM_LEVEL = 10;
    // A quadratic curve keeps level 1 near 1.1:1 while level 10 reaches 3:1.
    private const double BASE_RATIO = 1.1d;
    private const double LEVEL_RATIO_SCALE = 0.019d;
    private const double PIXEL_FRACTION_THRESHOLD = 0.5d;

    private static readonly Dictionary<CacheKey, bool> _cache = new();
    private static readonly Queue<CacheKey> _cacheOrder = new();
    private static readonly Vector3 _outlineHue = ShaderHueTranslator.GetOutlineHueVector(1f);
    private static readonly Vector3 _whiteOutlineColor = new(1f, 1f, 1f);
    private static readonly Vector3 _spotlightOuterHue = ShaderHueTranslator.GetHueVector(0, false, 0.16f);
    private static readonly Vector3 _spotlightInnerHue = ShaderHueTranslator.GetHueVector(0, false, 0.28f);
    private static readonly Texture2D _whiteTexture = SolidColorTextureCache.GetTexture(Color.White);
    private static readonly double[] _srgbToLinearLut = CreateSrgbToLinearLut();

    private readonly record struct CacheKey(
        ushort Graphic,
        ushort Hue,
        bool PartialHue,
        bool SpectralHue,
        double BackgroundLuminance,
        byte MinimumContrastLevel
    );

    /// <summary>
    /// Whether the item is hard to see against the given background luminance.
    /// </summary>
    /// <param name="graphic">Item art graphic.</param>
    /// <param name="itemHue">Item hue, flags included.</param>
    /// <param name="partialHue">Whether the item uses partial-hue rendering.</param>
    /// <param name="sourceRectangle">Real art bounds within the full art, as from <c>GetRealArtBounds</c>.</param>
    /// <param name="backgroundLuminance">Relative luminance of the background behind the item.</param>
    /// <param name="minimumContrastLevel">Configured sensitivity, clamped to <c>1..10</c>.</param>
    /// <returns>True when the item is hard to distinguish from the background.</returns>
    public static bool IsLowContrast(
        ushort graphic,
        ushort itemHue,
        bool partialHue,
        Rectangle sourceRectangle,
        double backgroundLuminance,
        byte minimumContrastLevel
    )
    {
        if (sourceRectangle.Width <= 0 || sourceRectangle.Height <= 0)
            return false;

        ushort hue = itemHue;
        bool partial = partialHue;
        bool spectral = NormalizeItemHueForRendering(ref hue, ref partial);
        byte level = Math.Clamp(minimumContrastLevel, MINIMUM_LEVEL, MAXIMUM_LEVEL);

        var key = new CacheKey(graphic, hue, partial, spectral, backgroundLuminance, level);

        if (_cache.TryGetValue(key, out bool result))
            return result;

        double minimumContrastRatio = BASE_RATIO + level * level * LEVEL_RATIO_SCALE;
        ArtInfo artInfo = Client.Game.UO.Arts.GetArtPixels(graphic);
        result = HasLowContrastSample(
            artInfo.Pixels,
            artInfo.Width,
            artInfo.Height,
            sourceRectangle,
            hue,
            partial,
            spectral,
            backgroundLuminance,
            minimumContrastRatio
        );
        AddCacheResult(key, result);

        return result;
    }

    /// <summary>Mean relative luminance of the opaque pixels in a region of a sprite.</summary>
    /// <param name="pixels">RGBA8888 pixels; fully transparent pixels are ignored.</param>
    /// <param name="width">Row width of <paramref name="pixels"/>.</param>
    /// <param name="height">Number of rows in <paramref name="pixels"/>.</param>
    /// <param name="region">Area to sample, clamped to the sprite.</param>
    /// <returns>The mean luminance, or zero when the region has no opaque pixels.</returns>
    public static double GetAverageLuminance(ReadOnlySpan<uint> pixels, int width, int height, Rectangle region)
    {
        if (width <= 0 || height <= 0 || pixels.Length < width * height)
            return 0d;

        int left = Math.Clamp(region.Left, 0, width);
        int top = Math.Clamp(region.Top, 0, height);
        int right = Math.Clamp(region.Right, left, width);
        int bottom = Math.Clamp(region.Bottom, top, height);

        if (right <= left || bottom <= top)
            return 0d;

        double total = 0d;
        long count = 0;

        for (int y = top; y < bottom; y++)
        {
            int rowOffset = y * width;

            for (int x = left; x < right; x++)
            {
                uint pixel = pixels[rowOffset + x];

                if ((pixel & 0xFF000000u) == 0)
                    continue;

                total += GetRelativeLuminance(pixel);
                count++;
            }
        }

        return count == 0 ? 0d : total / count;
    }

    /// <summary>Relative luminance of a packed RGBA8888 pixel.</summary>
    /// <param name="packed">Pixel in RGBA8888 byte order.</param>
    public static double GetRelativeLuminance(uint packed) =>
        GetRelativeLuminance(
            (byte)(packed & 0xFF),
            (byte)((packed >> 8) & 0xFF),
            (byte)((packed >> 16) & 0xFF)
        );

    /// <summary>Draws an outline following the visible item pixels.</summary>
    /// <param name="batcher">The renderer for the current item.</param>
    /// <param name="texture">The item's atlas texture.</param>
    /// <param name="destination">Where the item is drawn.</param>
    /// <param name="source">Real art bounds in atlas coordinates.</param>
    /// <param name="spriteBounds">The sprite's full atlas rectangle, used to keep the outline inside the sprite.</param>
    public static void DrawBorder(
        UltimaBatcher2D batcher,
        Texture2D texture,
        Rectangle destination,
        Rectangle source,
        Rectangle spriteBounds
    )
    {
        if (source.Width <= 0 || source.Height <= 0 || destination.Width <= 0 || destination.Height <= 0)
            return;

        Rectangle outlineSource = InflateRectangleWithinBounds(
            source,
            OUTLINE_PADDING,
            0,
            OUTLINE_PADDING,
            OUTLINE_PADDING,
            spriteBounds
        );
        Vector2 scale = new(
            destination.Width / (float)source.Width,
            destination.Height / (float)source.Height
        );
        Vector2 position = new(
            destination.X - ((source.X - outlineSource.X) * scale.X),
            destination.Y - ((source.Y - outlineSource.Y) * scale.Y)
        );

        batcher.DrawOutlined(
            texture,
            position,
            outlineSource,
            _outlineHue,
            _whiteOutlineColor,
            0f,
            Vector2.Zero,
            scale,
            SpriteEffects.None,
            0f
        );
    }

    /// <summary>Draws a soft glow just outside the item.</summary>
    /// <param name="batcher">The renderer for the current item.</param>
    /// <param name="destination">The item's drawn area.</param>
    /// <param name="clipBounds">Area the glow may cover.</param>
    public static void DrawSpotlight(UltimaBatcher2D batcher, Rectangle destination, Rectangle clipBounds)
    {
        DrawClippedRectangle(batcher, InflateRectangle(destination, 4), clipBounds, _spotlightOuterHue);
        DrawClippedRectangle(batcher, InflateRectangle(destination, 2), clipBounds, _spotlightInnerHue);
    }

    /// <summary>Fills the given rectangle with the spotlight tint.</summary>
    /// <param name="batcher">The renderer for the current item.</param>
    /// <param name="rectangle">Area to fill.</param>
    public static void DrawFull(UltimaBatcher2D batcher, Rectangle rectangle) =>
        batcher.Draw(_whiteTexture, rectangle, _spotlightInnerHue);

    /// <summary>Grows a rectangle by <paramref name="padding"/> on every side.</summary>
    /// <param name="rectangle">Rectangle to grow.</param>
    /// <param name="padding">Amount added on each side.</param>
    public static Rectangle InflateRectangle(Rectangle rectangle, int padding) =>
        new(
            rectangle.X - padding,
            rectangle.Y - padding,
            rectangle.Width + (padding * 2),
            rectangle.Height + (padding * 2)
        );

    private static void DrawClippedRectangle(UltimaBatcher2D batcher, Rectangle rectangle, Rectangle clipBounds, Vector3 hue)
    {
        int left = Math.Max(rectangle.Left, clipBounds.Left);
        int top = Math.Max(rectangle.Top, clipBounds.Top);
        int right = Math.Min(rectangle.Right, clipBounds.Right);
        int bottom = Math.Min(rectangle.Bottom, clipBounds.Bottom);

        if (right <= left || bottom <= top)
            return;

        batcher.Draw(_whiteTexture, new Rectangle(left, top, right - left, bottom - top), hue);
    }

    private static Rectangle InflateRectangleWithinBounds(
        Rectangle rectangle,
        int leftPadding,
        int topPadding,
        int rightPadding,
        int bottomPadding,
        Rectangle bounds
    )
    {
        leftPadding = Math.Max(0, Math.Min(leftPadding, rectangle.Left - bounds.Left));
        topPadding = Math.Max(0, Math.Min(topPadding, rectangle.Top - bounds.Top));
        rightPadding = Math.Max(0, Math.Min(rightPadding, bounds.Right - rectangle.Right));
        bottomPadding = Math.Max(0, Math.Min(bottomPadding, bounds.Bottom - rectangle.Bottom));

        return new Rectangle(
            rectangle.X - leftPadding,
            rectangle.Y - topPadding,
            rectangle.Width + leftPadding + rightPadding,
            rectangle.Height + topPadding + bottomPadding
        );
    }

    private static bool NormalizeItemHueForRendering(ref ushort hue, ref bool partialHue)
    {
        if ((hue & PARTIAL_HUE_FLAG) != 0)
        {
            partialHue = true;
            hue &= 0x7FFF;
        }

        if (hue == 0)
            partialHue = false;

        if ((hue & SPECTRAL_HUE_FLAG) == 0)
            return false;

        hue = 0;
        partialHue = false;
        return true;
    }

    private static void AddCacheResult(CacheKey key, bool result)
    {
        if (_cache.Count >= CACHE_MAX_ENTRIES)
        {
            while (_cache.Count >= CACHE_MAX_ENTRIES && _cacheOrder.Count > 0)
                _cache.Remove(_cacheOrder.Dequeue());

            if (_cache.Count >= CACHE_MAX_ENTRIES)
            {
                _cache.Clear();
                _cacheOrder.Clear();
            }
        }

        _cache[key] = result;
        _cacheOrder.Enqueue(key);
    }

    private static bool HasLowContrastSample(
        ReadOnlySpan<uint> pixels,
        int pixelWidth,
        int pixelHeight,
        Rectangle sourceRectangle,
        ushort hue,
        bool partialHue,
        bool spectralHue,
        double backgroundLuminance,
        double minimumContrastRatio
    )
    {
        if (pixels.IsEmpty || pixelWidth <= 0 || pixelHeight <= 0 || pixels.Length < pixelWidth * pixelHeight)
            return false;

        sourceRectangle = ClampRectangleToPixelBounds(sourceRectangle, pixelWidth, pixelHeight);

        if (sourceRectangle.Width <= 0 || sourceRectangle.Height <= 0)
            return false;

        Span<uint> hueColors = stackalloc uint[32];
        bool hasHueColors = TryFillHueColors(hue, hueColors);
        double contrastTotal = 0d;
        double lowContrastWeight = 0d;
        double totalWeight = 0d;

        for (int y = sourceRectangle.Top; y < sourceRectangle.Bottom; y++)
        {
            int rowOffset = y * pixelWidth;

            for (int x = sourceRectangle.Left; x < sourceRectangle.Right; x++)
            {
                uint pixel = pixels[rowOffset + x];

                if ((pixel & 0xFF000000u) == 0)
                    continue;

                uint rendered = ApplyItemHue(pixel, hue, partialHue, spectralHue, hasHueColors, hueColors);
                double itemAlpha = ((rendered >> 24) & 0xFF) / 255d;
                if (itemAlpha <= 0d)
                    continue;

                double itemLuminance = GetRelativeLuminance(rendered);
                double renderedItemLuminance = itemLuminance * itemAlpha
                    + backgroundLuminance * (1d - itemAlpha);
                double contrast = GetContrastRatio(renderedItemLuminance, backgroundLuminance);

                contrastTotal += contrast * itemAlpha;

                if (contrast < minimumContrastRatio)
                    lowContrastWeight += itemAlpha;

                totalWeight += itemAlpha;
            }
        }

        return totalWeight > 0d
            && contrastTotal / totalWeight < minimumContrastRatio
            && lowContrastWeight / totalWeight >= PIXEL_FRACTION_THRESHOLD;
    }

    private static Rectangle ClampRectangleToPixelBounds(Rectangle rectangle, int width, int height)
    {
        int left = Math.Clamp(rectangle.Left, 0, width);
        int top = Math.Clamp(rectangle.Top, 0, height);
        int right = Math.Clamp(rectangle.Right, left, width);
        int bottom = Math.Clamp(rectangle.Bottom, top, height);

        return new Rectangle(left, top, right - left, bottom - top);
    }

    private static bool TryFillHueColors(ushort hue, Span<uint> hueColors)
    {
        if (hue == 0 || hue >= Client.Game.UO.FileManager.Hues.HuesCount)
            return false;

        hue -= 1;
        int group = hue >> 3;
        int entry = hue % 8;

        for (int i = 0; i < hueColors.Length; i++)
            hueColors[i] = HuesHelper.Color16To32(Client.Game.UO.FileManager.Hues.HuesRange[group].Entries[entry].ColorTable[i]);

        return true;
    }

    private static uint ApplyItemHue(uint color, ushort hue, bool partialHue, bool spectralHue, bool hasHueColors, ReadOnlySpan<uint> hueColors)
    {
        if (spectralHue)
        {
            double spectralRed = (color & 0xFF) / 255d;
            double sourceAlpha = ((color >> 24) & 0xFF) / 255d;
            byte alpha = (byte)(sourceAlpha * Math.Clamp(1d - spectralRed * 1.5d, 0d, 1d) * 255d);
            return (uint)alpha << 24;
        }

        if (hue == 0)
            return color;

        if (!hasHueColors)
            return color;

        byte red = (byte)(color & 0xFF);
        byte green = (byte)((color >> 8) & 0xFF);
        byte blue = (byte)((color >> 16) & 0xFF);
        int red5 = red >> 3;

        if (partialHue && (red != green || red != blue))
            return (HuesHelper.Color16To32(HuesHelper.Color32To16(color)) & 0x00FFFFFFu) |
                   (color & 0xFF000000u);

        return (hueColors[red5] & 0x00FFFFFFu) | (color & 0xFF000000u);
    }

    /// <summary>Relative luminance of an sRGB colour.</summary>
    /// <param name="r">Red channel.</param>
    /// <param name="g">Green channel.</param>
    /// <param name="b">Blue channel.</param>
    public static double GetRelativeLuminance(byte r, byte g, byte b) =>
        0.2126d * _srgbToLinearLut[r] + 0.7152d * _srgbToLinearLut[g] + 0.0722d * _srgbToLinearLut[b];

    private static double GetContrastRatio(double luminanceA, double luminanceB)
    {
        double lighter = Math.Max(luminanceA, luminanceB);
        double darker = Math.Min(luminanceA, luminanceB);

        return (lighter + 0.05d) / (darker + 0.05d);
    }

    private static double ToLinear(byte value)
    {
        double channel = value / 255d;
        return channel <= 0.03928d
            ? channel / 12.92d
            : Math.Pow((channel + 0.055d) / 1.055d, 2.4d);
    }

    private static double[] CreateSrgbToLinearLut()
    {
        double[] lut = new double[256];

        for (int i = 0; i < lut.Length; i++)
            lut[i] = ToLinear((byte)i);

        return lut;
    }
}
