using System;
using System.IO;
using System.IO.Compression;
using UnityEngine;

namespace CritterCrafter
{
    /// <summary>Minimal PNG encoder (8-bit RGBA). Works without a GPU or UnityEngine.Texture2D.</summary>
    public static class PngWriter
    {
        /// <summary>Encodes pixels given bottom row first (Unity's texture order) as a top-down PNG.</summary>
        public static byte[] Encode(Color32[] pixels, int width, int height)
        {
            var raw = new byte[(width * 4 + 1) * height];
            int o = 0;
            for (int y = height - 1; y >= 0; y--)
            {
                raw[o++] = 1; // "Sub" filter: each byte minus the one four bytes to its left
                int row = y * width;
                for (int x = 0; x < width; x++)
                {
                    var c = pixels[row + x];
                    var l = x > 0 ? pixels[row + x - 1] : default;
                    raw[o++] = (byte)(c.r - l.r); raw[o++] = (byte)(c.g - l.g); raw[o++] = (byte)(c.b - l.b); raw[o++] = (byte)(c.a - l.a);
                }
            }

            using var ms = new MemoryStream();
            ms.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }, 0, 8);
            var ihdr = new byte[13];
            WriteBE(ihdr, 0, (uint)width); WriteBE(ihdr, 4, (uint)height);
            ihdr[8] = 8; ihdr[9] = 6; // 8 bits, RGBA
            Chunk(ms, "IHDR", ihdr);
            Chunk(ms, "IDAT", Zlib(raw));
            Chunk(ms, "IEND", new byte[0]);
            return ms.ToArray();
        }

        static byte[] Zlib(byte[] data)
        {
            using var ms = new MemoryStream();
            ms.WriteByte(0x78); ms.WriteByte(0x9C);
            using (var ds = new DeflateStream(ms, System.IO.Compression.CompressionLevel.Optimal, true)) ds.Write(data, 0, data.Length);
            uint a = 1, b = 0;
            foreach (var d in data) { a = (a + d) % 65521; b = (b + a) % 65521; }
            var adler = new byte[4];
            WriteBE(adler, 0, (b << 16) | a);
            ms.Write(adler, 0, 4);
            return ms.ToArray();
        }

        static void Chunk(Stream s, string type, byte[] data)
        {
            var len = new byte[4]; WriteBE(len, 0, (uint)data.Length);
            s.Write(len, 0, 4);
            var t = System.Text.Encoding.ASCII.GetBytes(type);
            s.Write(t, 0, 4);
            s.Write(data, 0, data.Length);
            uint crc = Crc(Crc(0xFFFFFFFFu, t), data) ^ 0xFFFFFFFFu;
            var c = new byte[4]; WriteBE(c, 0, crc);
            s.Write(c, 0, 4);
        }

        static uint[] _table;
        static uint Crc(uint crc, byte[] data)
        {
            if (_table == null)
            {
                var t = new uint[256];
                for (uint n = 0; n < 256; n++)
                {
                    uint c = n;
                    for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
                    t[n] = c;
                }
                _table = t;
            }
            foreach (var d in data) crc = _table[(crc ^ d) & 0xFF] ^ (crc >> 8);
            return crc;
        }

        static void WriteBE(byte[] b, int o, uint v)
        {
            b[o] = (byte)(v >> 24); b[o + 1] = (byte)(v >> 16); b[o + 2] = (byte)(v >> 8); b[o + 3] = (byte)v;
        }
    }
}
