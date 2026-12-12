using System;
using System.Collections.Generic;
using ClassicUO.Renderer;
using FluentAssertions;
using Xunit;

namespace ClassicUO.UnitTests.Renderer;

public class PixelPickerTests
{
    private readonly Random _rng = new(12345);

    [Fact]
    public void MatchesReferenceImplementation_ShortBiased()
    {
        MatchRandomTextures(new PixelPicker(true));
    }

    [Fact]
    public void MatchesReferenceImplementation_LongBiased()
    {
        MatchRandomTextures(new PixelPicker(false));
    }

    [Fact]
    public void HandlesDegenerateTextures()
    {
        RunDegenerateCase(1, 1, [0u]);
        RunDegenerateCase(1, 1, [0xFFFFFFFFu]);
        RunDegenerateCase(64, 64, new uint[64 * 64]); // fully transparent
        RunDegenerateCase(64, 64, Fill(64 * 64, 0xFFFFFFFFu)); // fully opaque
    }

    [Fact]
    public void RepeatedSetIsIgnored()
    {
        var picker = new PixelPicker(true);
        uint[] first = new uint[20 * 20];
        for (int i = 5; i < 15; i++)
        {
            first[i] = 0xFFFFFFFFu; // opaque run on row 0
        }

        uint[] second = new uint[20 * 20]; // all transparent
        picker.Set(1, 20, 20, first);
        picker.Set(1, 20, 20, second); // must be a no-op

        picker.Get(1, 11, 0).Should().BeTrue(); // strictly inside the opaque run
        picker.GetDimensions(1, out int w, out int h);
        Assert.Equal(20, w);
        Assert.Equal(20, h);
    }

    [Fact]
    public void Get_FindsTheFirstPixelOfAnOpaqueRun()
    {
        var pixels = new uint[16 * 16];

        for (int i = 5; i <= 7; i++)
        {
            pixels[i + 3 * 16] = 0xFFFFFFFFu;
        }

        var picker = new PixelPicker(true);
        picker.Set(1, 16, 16, pixels);

        picker.Get(1, 4, 3).Should().BeFalse();
        picker.Get(1, 5, 3).Should().BeTrue();
        picker.Get(1, 7, 3).Should().BeTrue();
        picker.Get(1, 8, 3).Should().BeFalse();
    }

    [Fact]
    public void Get_FindsALoneOpaquePixel()
    {
        var pixels = new uint[16 * 16];
        pixels[10 + 10 * 16] = 0xFFFFFFFFu;

        var picker = new PixelPicker(true);
        picker.Set(1, 16, 16, pixels);

        picker.Get(1, 10, 10).Should().BeTrue();
    }

    [Fact]
    public void Get_WithRange_ReachesOutsideTheSprite()
    {
        var pixels = new uint[16 * 16];
        pixels[0] = 0xFFFFFFFFu;

        var picker = new PixelPicker(true);
        picker.Set(1, 16, 16, pixels);

        picker.Get(1, -2, -2, extraRange: 1).Should().BeFalse();
        picker.Get(1, -2, -2, extraRange: 2).Should().BeTrue();
    }

    [Fact]
    public void Get_WithRange_DoesNotAcceptTheBoundingBoxOfThinArt()
    {
        var pixels = new uint[16 * 16];

        for (int i = 2; i <= 13; i++)
        {
            pixels[i + i * 16] = 0xFFFFFFFFu;
        }

        var picker = new PixelPicker(true);
        picker.Set(1, 16, 16, pixels);

        // Corners of the diagonal's bounding box, far from any opaque pixel.
        picker.Get(1, 2, 13, extraRange: 1).Should().BeFalse();
        picker.Get(1, 13, 2, extraRange: 1).Should().BeFalse();

        picker.Get(1, 3, 2, extraRange: 1).Should().BeTrue();
    }

    private void RunDegenerateCase(int w, int h, uint[] pixels)
    {
        var picker = new PixelPicker(true);
        var reference = new ReferencePicker();
        picker.Set(7, w, h, pixels);
        reference.Set(7, w, h, pixels);

        for (int y = -2; y <= h + 2; y++)
        {
            for (int x = -2; x <= w + 2; x++)
            {
                Assert.Equal(reference.Get(7, x, y), picker.Get(7, x, y));
            }
        }
    }

    private void MatchRandomTextures(PixelPicker picker)
    {
        var reference = new ReferencePicker();

        for (int t = 0; t < 60; t++)
        {
            int w = _rng.Next(1, 140);
            int h = _rng.Next(1, 140);
            uint[] pixels = new uint[w * h];
            for (int i = 0; i < pixels.Length; i++)
            {
                pixels[i] = _rng.Next(4) == 0 ? 0u : 0xFFFFFFFFu;
            }

            ulong id = (ulong)(1000 + t);
            picker.Set(id, w, h, pixels);
            reference.Set(id, w, h, pixels);

            picker.GetDimensions(id, out int pw, out int ph);
            reference.GetDimensions(id, out int rw, out int rh);
            Assert.Equal(rw, pw);
            Assert.Equal(rh, ph);

            for (int q = 0; q < 3000; q++)
            {
                int x = _rng.Next(-6, w + 6);
                int y = _rng.Next(-6, h + 6);
                int extra = _rng.Next(3) == 0 ? _rng.Next(1, 3) : 0;
                double scale = _rng.Next(4) == 0 ? 0.5 : 1.0;

                Assert.Equal(
                    reference.Get(id, x, y, scale, extra),
                    picker.Get(id, x, y, scale, extra)
                );
            }
        }
    }

    private static uint[] Fill(int count, uint value)
    {
        uint[] result = new uint[count];
        for (int i = 0; i < count; i++)
        {
            result[i] = value;
        }
        return result;
    }

    /// <summary>
    /// Answers each query straight from the source pixels, so it is an oracle for what the picker
    /// should report rather than for how an earlier implementation reported it.
    /// </summary>
    private sealed class ReferencePicker
    {
        private readonly Dictionary<ulong, (int Width, int Height, uint[] Pixels)> _textures = new();

        public void Set(ulong textureId, int width, int height, ReadOnlySpan<uint> pixels)
        {
            if (_textures.ContainsKey(textureId))
            {
                return;
            }

            _textures[textureId] = (width, height, pixels.ToArray());
        }

        public void GetDimensions(ulong textureId, out int width, out int height)
        {
            if (_textures.TryGetValue(textureId, out (int Width, int Height, uint[] Pixels) texture))
            {
                width = texture.Width;
                height = texture.Height;

                return;
            }

            width = height = 0;
        }

        public bool Get(ulong textureId, int x, int y, double scale = 1f, int extraRange = 0)
        {
            if (!_textures.TryGetValue(textureId, out (int Width, int Height, uint[] Pixels) texture))
            {
                return false;
            }

            if (scale != 1f)
            {
                x = (int)(x / scale);
                y = (int)(y / scale);
            }

            for (int dy = -extraRange; dy <= extraRange; dy++)
            {
                for (int dx = -extraRange; dx <= extraRange; dx++)
                {
                    int sampleX = x + dx;
                    int sampleY = y + dy;

                    if (sampleX < 0 || sampleX >= texture.Width || sampleY < 0 || sampleY >= texture.Height)
                    {
                        continue;
                    }

                    if (texture.Pixels[sampleX + sampleY * texture.Width] != 0)
                    {
                        return true;
                    }
                }
            }

            return false;
        }
    }
}
