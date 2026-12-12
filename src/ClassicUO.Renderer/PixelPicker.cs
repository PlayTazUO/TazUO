using System;
using System.Collections.Generic;
using ClassicUO.Utility.Collections;

namespace ClassicUO.Renderer
{
    public sealed class PixelPicker(bool shortIdBiased)
    {
        private const int INITIAL_DATA_COUNT = 0x40000; // 256kb

        private readonly FastUlongLookupTable<int?> _ids = new(shortIdBiased);
        private readonly List<byte> _data = new(INITIAL_DATA_COUNT); // list<t> access is 10% slower than t[].

        // Width/height packed into one int (both fit in 16 bits for every UO sprite). Stored in a
        // compact lookup instead of the RLE stream so the out-of-bounds fast path - the vast
        // majority of pixel checks - never touches the big _data list and its cache misses.
        private readonly FastUlongLookupTable<int> _dimensions = new(shortIdBiased);

        // Per-texture, per-row jump points into the RLE stream. The stream is a flat run of spans
        // that can cross row boundaries, so a row records the data offset of the span containing
        // its first pixel, that span's start pixel, and its transparency state. Lets Get() resume
        // the span walk at the cursor's row instead of re-walking the whole texture from pixel 0.
        private readonly FastUlongLookupTable<RowInfo[]> _rows = new(shortIdBiased);

        /// <summary>
        /// Whether the texture has an opaque pixel at the given point, or within
        /// <paramref name="extraRange" /> of it.
        /// </summary>
        /// <param name="textureId">Texture the query applies to.</param>
        /// <param name="x">Query X in sprite pixels.</param>
        /// <param name="y">Query Y in sprite pixels.</param>
        /// <param name="scale">Divides the query point before testing, for scaled draws.</param>
        /// <param name="extraRange">
        ///     Box radius to accept around any opaque pixel. 0 resumes the span walk at the queried
        ///     row; anything higher widens it to the rows the radius spans.
        /// </param>
        /// <returns>Whether an accepted pixel is opaque.</returns>
        public bool Get(ulong textureId, int x, int y, double scale = 1f, int extraRange = 0)
        {
            int? index = _ids.Get(textureId);
            if (!index.HasValue)
                return false;

            if (scale != 1f)
            {
                x = (int)(x / scale);
                y = (int)(y / scale);
            }

            int packed = _dimensions.Get(textureId);
            int width = packed & 0xFFFF;
            int height = packed >> 16;

            if (extraRange != 0)
            {
                // The dilated query reaches extraRange outside the sprite, so it gets a looser bound
                // than the exact one below.
                if (x < -extraRange || x >= width + extraRange || y < -extraRange || y >= height + extraRange)
                    return false;

                return GetDilated(textureId, index.Value, x, y, width, height, extraRange);
            }

            if (x < 0 || x >= width || y < 0 || y >= height)
            {
                return false;
            }

            RowInfo[] rows = _rows.Get(textureId);
            if (rows == null || rows.Length == 0)
            {
                return GetWalk(index.Value, x, y, width);
            }

            ref RowInfo row = ref rows[y];
            int textureIdx = row.DataIndex;
            int current = row.CurrentPixel;
            bool inTransparentSpan = row.InTransparentSpan;
            int target = x + y * width;

            // A span covers [current, current + spanLength), so the target is only ruled out of a span
            // once current has passed it, never when it has merely reached it.
            while (current <= target)
            {
                int spanLength = ReadIntegerFromData(ref textureIdx);
                current += spanLength;
                if (target < current)
                {
                    return !inTransparentSpan;
                }
                inTransparentSpan = !inTransparentSpan;
            }
            return false;
        }

        /// <summary>
        /// Exact span walk from the texture's first pixel, for a texture with no recorded row data.
        /// </summary>
        /// <param name="textureIdx">Offset of the texture's entry in the RLE stream.</param>
        /// <param name="x">Query X in sprite pixels.</param>
        /// <param name="y">Query Y in sprite pixels.</param>
        /// <param name="width">Sprite width.</param>
        /// <returns>Whether the queried pixel is opaque.</returns>
        private bool GetWalk(int textureIdx, int x, int y, int width)
        {
            // Skip the width/height varints at the head of the texture data.
            _ = ReadIntegerFromData(ref textureIdx);
            _ = ReadIntegerFromData(ref textureIdx);

            int current = 0;
            int target = x + y * width;
            bool inTransparentSpan = true;

            while (current <= target)
            {
                current += ReadIntegerFromData(ref textureIdx);

                if (target < current)
                {
                    return !inTransparentSpan;
                }

                inTransparentSpan = !inTransparentSpan;
            }

            return false;
        }

        /// <summary>
        /// Whether any opaque pixel lies within <paramref name="extraRange" /> of the query point.
        /// </summary>
        /// <remarks>
        ///     Only rows within the radius can contribute, so the walk resumes at the first of them
        ///     and stops after the last - bounding it to 2 * extraRange + 1 rows rather than to
        ///     everything preceding the cursor.
        /// </remarks>
        /// <param name="textureId">Texture whose row jump points to use.</param>
        /// <param name="textureIdx">Offset of the texture's entry in the RLE stream.</param>
        /// <param name="x">Query X in sprite pixels.</param>
        /// <param name="y">Query Y in sprite pixels.</param>
        /// <param name="width">Sprite width.</param>
        /// <param name="height">Sprite height.</param>
        /// <param name="extraRange">Box radius to accept around any opaque pixel.</param>
        /// <returns>Whether an accepted pixel is opaque.</returns>
        private bool GetDilated(ulong textureId, int textureIdx, int x, int y, int width, int height, int extraRange)
        {
            int firstRow = Math.Max(0, y - extraRange);
            int lastRow = Math.Min(height - 1, y + extraRange);

            if (firstRow > lastRow)
            {
                return false;
            }

            int lastRelevant = (lastRow * width) + width - 1;
            RowInfo[] rows = _rows.Get(textureId);

            int current;
            bool inTransparentSpan;

            if (rows != null && firstRow < rows.Length)
            {
                ref RowInfo row = ref rows[firstRow];
                textureIdx = row.DataIndex;
                current = row.CurrentPixel;
                inTransparentSpan = row.InTransparentSpan;
            }
            else
            {
                // Skip the width/height varints at the head of the texture data.
                _ = ReadIntegerFromData(ref textureIdx);
                _ = ReadIntegerFromData(ref textureIdx);
                current = 0;
                inTransparentSpan = true;
            }

            while (current <= lastRelevant)
            {
                int spanStart = current;
                current += ReadIntegerFromData(ref textureIdx);

                if (!inTransparentSpan && SpanWithinRange(spanStart, current - 1, x, y, width, extraRange))
                {
                    return true;
                }

                inTransparentSpan = !inTransparentSpan;
            }

            return false;
        }

        /// <summary>
        /// Whether any pixel of an opaque span lies within <paramref name="extraRange" /> of the query
        /// point, measured as a box. A span is a linear run and so may cover several rows; only those
        /// inside the query's vertical window are examined.
        /// </summary>
        /// <param name="spanStart">Linear index of the span's first pixel.</param>
        /// <param name="spanEnd">Linear index of the span's last pixel, inclusive.</param>
        /// <param name="x">Query X in sprite pixels.</param>
        /// <param name="y">Query Y in sprite pixels.</param>
        /// <param name="width">Sprite width.</param>
        /// <param name="extraRange">Box radius around the query point.</param>
        /// <returns>Whether the span reaches the query point's box.</returns>
        private static bool SpanWithinRange(int spanStart, int spanEnd, int x, int y, int width, int extraRange)
        {
            int firstRow = Math.Max(spanStart / width, y - extraRange);
            int lastRow = Math.Min(spanEnd / width, y + extraRange);

            for (int row = firstRow; row <= lastRow; row++)
            {
                int rowBase = row * width;
                int left = Math.Max(spanStart, rowBase) - rowBase;
                int right = Math.Min(spanEnd, rowBase + width - 1) - rowBase;

                if (x + extraRange >= left && x - extraRange <= right)
                {
                    return true;
                }
            }

            return false;
        }

        public void GetDimensions(ulong textureId, out int width, out int height)
        {
            if (!_ids.Get(textureId).HasValue)
            {
                width = height = 0;
                return;
            }

            int packed = _dimensions.Get(textureId);
            width = packed & 0xFFFF;
            height = packed >> 16;
        }

        public void Set(ulong textureId, int width, int height, ReadOnlySpan<uint> pixels)
        {
            if (_ids.Get(textureId).HasValue)
                return;

            int begin = _data.Count;
            WriteIntegerToData(width);
            WriteIntegerToData(height);

            RowInfo[] rows = height > 0 ? new RowInfo[height] : [];
            if (height > 0)
            {
                rows[0] = new RowInfo(_data.Count, 0, true);
            }

            bool countingTransparent = true;
            int count = 0;
            int spanStart = 0;
            for (int i = 0, len = width * height; i < len; i++)
            {
                if (i != 0 && i % width == 0)
                {
                    // The span currently being counted is the one that contains pixel i (it may
                    // have begun in an earlier row). _data.Count is where its length lands when it
                    // closes, so the walk can resume mid-texture.
                    rows[i / width] = new RowInfo(_data.Count, spanStart, countingTransparent);
                }

                bool isTransparent = pixels[i] == 0;
                if (countingTransparent != isTransparent)
                {
                    WriteIntegerToData(count);
                    countingTransparent = !countingTransparent;
                    count = 0;
                    spanStart = i;
                }
                count += 1;
            }
            WriteIntegerToData(count);
            _ids.Set(textureId, begin);
            _dimensions.Set(textureId, width | (height << 16));
            _rows.Set(textureId, rows);
        }

        private void WriteIntegerToData(int value)
        {
            while (value > 0x7f)
            {
                _data.Add((byte)((value & 0x7f) | 0x80));
                value >>= 7;
            }
            _data.Add((byte)value);
        }

        private int ReadIntegerFromData(ref int index)
        {
            int value = 0;
            int shift = 0;
            while (true)
            {
                byte data = _data[index++];
                value += (data & 0x7f) << shift;
                if ((data & 0x80) == 0x00)
                {
                    return value;
                }
                shift += 7;
            }
        }

        private readonly struct RowInfo
        {
            public readonly int DataIndex;
            public readonly int CurrentPixel;
            public readonly bool InTransparentSpan;

            public RowInfo(int dataIndex, int currentPixel, bool inTransparentSpan)
            {
                DataIndex = dataIndex;
                CurrentPixel = currentPixel;
                InTransparentSpan = inTransparentSpan;
            }
        }
    }
}
