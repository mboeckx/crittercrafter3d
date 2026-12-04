using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace CritterCrafter
{
    /// <summary>
    /// Writes an animated GIF (GIF89a, looping) from RGBA frames. One shared 256-colour palette is chosen
    /// for the whole animation by median cut, so colours do not flicker from frame to frame.
    /// Managed code only, so it is covered by the headless tests.
    /// </summary>
    public static class GifWriter
    {
        /// <param name="frames">Frames of width x height pixels, rows from the top unless bottomUp.</param>
        /// <param name="delayCs">Time each frame is shown, in hundredths of a second.</param>
        public static byte[] Encode(IList<Color32[]> frames, int width, int height, int delayCs, bool bottomUp = false)
        {
            if (frames == null || frames.Count == 0) throw new ArgumentException("no frames");
            if (width <= 0 || height <= 0 || width > 65535 || height > 65535) throw new ArgumentException("bad size");
            var palette = Palette(frames, width * height);
            var lut = new byte[32768];
            var lutDone = new bool[32768];

            using (var ms = new MemoryStream())
            {
                var w = new BinaryWriter(ms);
                w.Write(new[] { (byte)'G', (byte)'I', (byte)'F', (byte)'8', (byte)'9', (byte)'a' });
                w.Write((ushort)width); w.Write((ushort)height);
                w.Write((byte)0xF7);           // global colour table, 8 bits per channel, 256 entries
                w.Write((byte)0); w.Write((byte)0);
                for (int i = 0; i < 256; i++)
                {
                    var c = i < palette.Count ? palette[i] : new Color32(0, 0, 0, 255);
                    w.Write(c.r); w.Write(c.g); w.Write(c.b);
                }
                // loop forever (NETSCAPE2.0 application extension)
                w.Write((byte)0x21); w.Write((byte)0xFF); w.Write((byte)11);
                w.Write(System.Text.Encoding.ASCII.GetBytes("NETSCAPE2.0"));
                w.Write((byte)3); w.Write((byte)1); w.Write((ushort)0); w.Write((byte)0);

                var indices = new byte[width * height];
                foreach (var frame in frames)
                {
                    if (frame.Length != width * height) throw new ArgumentException("frame size does not match");
                    for (int y = 0; y < height; y++)
                    {
                        int src = (bottomUp ? height - 1 - y : y) * width, dst = y * width;
                        for (int x = 0; x < width; x++)
                        {
                            var c = frame[src + x];
                            int key = (c.r >> 3) << 10 | (c.g >> 3) << 5 | (c.b >> 3);
                            if (!lutDone[key]) { lut[key] = Nearest(palette, c); lutDone[key] = true; }
                            indices[dst + x] = lut[key];
                        }
                    }
                    // graphic control extension: frame delay, no transparency
                    w.Write((byte)0x21); w.Write((byte)0xF9); w.Write((byte)4);
                    w.Write((byte)0x04);       // disposal: leave in place
                    w.Write((ushort)Math.Max(1, delayCs));
                    w.Write((byte)0); w.Write((byte)0);
                    // image descriptor, whole canvas, no local table
                    w.Write((byte)0x2C); w.Write((ushort)0); w.Write((ushort)0);
                    w.Write((ushort)width); w.Write((ushort)height); w.Write((byte)0);
                    w.Write((byte)8);          // LZW minimum code size
                    Lzw(indices, w);
                    w.Write((byte)0);          // end of image data
                }
                w.Write((byte)0x3B);
                w.Flush();
                return ms.ToArray();
            }
        }

        static byte Nearest(List<Color32> palette, Color32 c)
        {
            int best = 0, bestD = int.MaxValue;
            for (int i = 0; i < palette.Count; i++)
            {
                var p = palette[i];
                int dr = p.r - c.r, dg = p.g - c.g, db = p.b - c.b;
                int d = 3 * dr * dr + 4 * dg * dg + 2 * db * db; // weighted towards what the eye notices
                if (d < bestD) { bestD = d; best = i; }
            }
            return (byte)best;
        }

        /// <summary>Median cut over a sample of every frame's pixels: up to 256 colours.</summary>
        static List<Color32> Palette(IList<Color32[]> frames, int pixelsPerFrame)
        {
            const int maxSamples = 160000;
            int step = Math.Max(1, (int)((long)pixelsPerFrame * frames.Count / maxSamples));
            // count distinct 15-bit colours first: small images with few colours keep them exactly
            var counts = new Dictionary<int, int>();
            var exact = new Dictionary<int, Color32>();
            long n = 0;
            foreach (var f in frames)
                for (int i = (int)(n++ % step); i < f.Length; i += step)
                {
                    var c = f[i];
                    int key = c.r << 16 | c.g << 8 | c.b;
                    counts[key] = counts.TryGetValue(key, out int k) ? k + 1 : 1;
                }
            var colours = new List<int>(counts.Keys);
            if (colours.Count <= 256)
            {
                var exactList = new List<Color32>();
                foreach (var key in colours) exactList.Add(new Color32((byte)(key >> 16), (byte)(key >> 8), (byte)key, 255));
                return exactList;
            }
            var boxes = new List<List<int>> { colours };
            while (boxes.Count < 256)
            {
                // split the box with the widest channel range (weighted by how many pixels it covers)
                int pick = -1, pickCh = 0; double pickScore = 0;
                for (int b = 0; b < boxes.Count; b++)
                {
                    if (boxes[b].Count < 2) continue;
                    Range(boxes[b], out int ch, out int range);
                    long weight = 0; foreach (var c in boxes[b]) weight += counts[c];
                    double score = range * Math.Sqrt(weight);
                    if (score > pickScore) { pickScore = score; pick = b; pickCh = ch; }
                }
                if (pick < 0) break;
                var box = boxes[pick];
                int shift = 16 - 8 * pickCh;
                box.Sort((a, c) => ((a >> shift) & 255).CompareTo((c >> shift) & 255));
                // split at the pixel-weighted median
                long total = 0; foreach (var c in box) total += counts[c];
                long acc = 0; int cut = 1;
                for (int i = 0; i < box.Count - 1; i++) { acc += counts[box[i]]; if (acc * 2 >= total) { cut = i + 1; break; } cut = i + 1; }
                boxes[pick] = box.GetRange(0, cut);
                boxes.Add(box.GetRange(cut, box.Count - cut));
            }
            var result = new List<Color32>();
            foreach (var box in boxes)
            {
                long r = 0, g = 0, bl = 0, wsum = 0;
                foreach (var c in box) { int k = counts[c]; r += ((c >> 16) & 255) * k; g += ((c >> 8) & 255) * k; bl += (c & 255) * k; wsum += k; }
                if (wsum > 0) result.Add(new Color32((byte)(r / wsum), (byte)(g / wsum), (byte)(bl / wsum), 255));
            }
            // a few k-means passes: move each palette colour to the middle of the pixels that use it
            var sums = new long[result.Count * 4];
            for (int pass = 0; pass < 3; pass++)
            {
                Array.Clear(sums, 0, sums.Length);
                foreach (var kv in counts)
                {
                    var c = new Color32((byte)(kv.Key >> 16), (byte)(kv.Key >> 8), (byte)kv.Key, 255);
                    int i = Nearest(result, c) * 4;
                    sums[i] += c.r * (long)kv.Value; sums[i + 1] += c.g * (long)kv.Value; sums[i + 2] += c.b * (long)kv.Value; sums[i + 3] += kv.Value;
                }
                for (int i = 0; i < result.Count; i++)
                {
                    long k = sums[i * 4 + 3];
                    if (k > 0) result[i] = new Color32((byte)(sums[i * 4] / k), (byte)(sums[i * 4 + 1] / k), (byte)(sums[i * 4 + 2] / k), 255);
                }
            }
            return result;
        }

        static void Range(List<int> box, out int channel, out int range)
        {
            int[] lo = { 255, 255, 255 }, hi = { 0, 0, 0 };
            foreach (var c in box)
                for (int ch = 0; ch < 3; ch++) { int v = (c >> (16 - 8 * ch)) & 255; if (v < lo[ch]) lo[ch] = v; if (v > hi[ch]) hi[ch] = v; }
            channel = 0; range = -1;
            for (int ch = 0; ch < 3; ch++) if (hi[ch] - lo[ch] > range) { range = hi[ch] - lo[ch]; channel = ch; }
        }

        /// <summary>GIF LZW with 8-bit pixels, written as data sub-blocks.</summary>
        static void Lzw(byte[] pixels, BinaryWriter w)
        {
            const int clear = 256, end = 257;
            var block = new byte[255]; int blockLen = 0;
            int bitBuf = 0, bitCount = 0, codeSize = 9, next = 258;
            var dict = new Dictionary<int, int>(8192);

            void Byte(byte b)
            {
                block[blockLen++] = b;
                if (blockLen == 255) { w.Write((byte)255); w.Write(block, 0, 255); blockLen = 0; }
            }
            void Emit(int code)
            {
                bitBuf |= code << bitCount; bitCount += codeSize;
                while (bitCount >= 8) { Byte((byte)bitBuf); bitBuf >>= 8; bitCount -= 8; }
            }

            Emit(clear);
            int prefix = pixels.Length > 0 ? pixels[0] : 0;
            for (int i = 1; i < pixels.Length; i++)
            {
                int k = pixels[i];
                int key = prefix << 8 | k;
                if (dict.TryGetValue(key, out int code)) { prefix = code; continue; }
                Emit(prefix);
                if (next < 4096)
                {
                    dict[key] = next++;
                    if (next > (1 << codeSize) && codeSize < 12) codeSize++;
                }
                else
                {
                    Emit(clear);
                    dict.Clear(); next = 258; codeSize = 9;
                }
                prefix = k;
            }
            Emit(prefix);
            Emit(end);
            if (bitCount > 0) Byte((byte)bitBuf);
            if (blockLen > 0) { w.Write((byte)blockLen); w.Write(block, 0, blockLen); }
        }
    }
}
