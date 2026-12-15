using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

// Offline only. One photographic palette for a whole clip prevents colour
// flicker. Each frame replaces the canvas, so WPF can seek directly by time.
sealed class FilmGif
{
    readonly List<byte[]> frames = new List<byte[]>();
    readonly List<int> delays = new List<int>();
    readonly int[] histogram = new int[65536];
    int width, height;

    static int Key(byte[] b, int i)
    {
        return (b[i + 2] >> 3) * 2048 + (b[i + 1] >> 2) * 32 + (b[i] >> 3);
    }

    public void Add(Bitmap image, int hundredths)
    {
        width = image.Width;
        height = image.Height;
        var bits = image.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        var data = new byte[bits.Stride * height];
        Marshal.Copy(bits.Scan0, data, 0, data.Length);
        image.UnlockBits(bits);
        frames.Add(data);
        delays.Add(hundredths);
        for (int i = 0; i < data.Length; i += 4)
            if (data[i + 3] >= 104) histogram[Key(data, i)]++;
    }

    sealed class Box
    {
        public int[] Keys;
        public int Axis;
        public double Score;
        public int Weight;

        public Box(int[] keys, int[] counts)
        {
            Keys = keys;
            Weight = keys.Sum(k => counts[k]);
            if (keys.Length < 2) return;
            for (int c = 0; c < 3; c++)
            {
                int channel = c;
                int span = keys.Max(k => Component(k, channel)) - keys.Min(k => Component(k, channel));
                double score = span * (c == 2 ? .8 : 1) * Math.Pow(Weight, .32);
                if (score > Score) { Axis = c; Score = score; }
            }
        }

        public static int Component(int key, int channel)
        {
            return channel == 0 ? (key >> 11) * 8 + 4 : channel == 1 ?
                ((key >> 5) & 63) * 4 + 2 : (key & 31) * 8 + 4;
        }
    }

    byte[] Palette(BinaryWriter writer)
    {
        var weights = histogram.Select(n => (int)Math.Pow(n, .75)).ToArray();
        var boxes = new List<Box> { new Box(Enumerable.Range(0, 65536).Where(k => weights[k] > 0).ToArray(), weights) };
        while (boxes.Count < 255)
        {
            var box = boxes.OrderByDescending(b => b.Score).First();
            if (box.Score == 0) break;
            var keys = box.Keys.OrderBy(k => Box.Component(k, box.Axis)).ToArray();
            int cut = 0, total = 0;
            do { total += weights[keys[cut++]]; } while (cut < keys.Length - 1 && 2 * total < box.Weight);
            boxes.Remove(box);
            boxes.Add(new Box(keys.Take(cut).ToArray(), weights));
            boxes.Add(new Box(keys.Skip(cut).ToArray(), weights));
        }
        var lookup = new byte[65536];
        var palette = new byte[256 * 3];
        for (int index = 1; index <= boxes.Count; index++)
        {
            var b = boxes[index - 1];
            foreach (int k in b.Keys) lookup[k] = (byte)index;
            for (int c = 0; c < 3; c++)
                palette[index * 3 + c] = (byte)Math.Round(b.Keys.Sum(k => (double)Box.Component(k, c) * weights[k]) / b.Weight);
        }
        writer.Write(palette);
        return lookup;
    }

    public void Save(string path)
    {
        using (var writer = new BinaryWriter(File.Create(path)))
        {
            writer.Write(System.Text.Encoding.ASCII.GetBytes("GIF89a"));
            writer.Write((ushort)width);
            writer.Write((ushort)height);
            writer.Write(new byte[] { 247, 0, 0 });
            var palette = Palette(writer);
            writer.Write(new byte[] { 33, 255, 11 });
            writer.Write(System.Text.Encoding.ASCII.GetBytes("NETSCAPE2.0"));
            writer.Write(new byte[] { 3, 1, 0, 0, 0 });
            for (int f = 0; f < frames.Count; f++)
            {
                writer.Write(new byte[] { 33, 249, 4, 9, (byte)delays[f], 0, 0, 0, 44, 0, 0, 0, 0 });
                writer.Write((ushort)width);
                writer.Write((ushort)height);
                writer.Write(new byte[] { 0, 8 });
                Compress(writer, frames[f], palette);
            }
            writer.Write((byte)59);
        }
    }

    static void Compress(BinaryWriter writer, byte[] rgba, byte[] palette)
    {
        var table = new Dictionary<int, int>(4096);
        int buffer = 0, bits = 0, size = 9;
        var data = new List<byte>();
        Action<int> emit = code => {
            buffer |= code << bits;
            bits += size;
            while (bits >= 8)
            {
                data.Add((byte)buffer);
                buffer >>= 8;
                bits -= 8;
            }
        };
        emit(256);
        int prefix = -1;
        for (int i = 0; i < rgba.Length; i += 4)
        {
            int pixel = rgba[i + 3] >= 104 ? palette[Key(rgba, i)] : 0;
            if (prefix < 0) { prefix = pixel; continue; }
            int pair = prefix * 256 + pixel, match;
            if (table.TryGetValue(pair, out match)) { prefix = match; continue; }
            emit(prefix);
            int next = 258 + table.Count;
            if (next == 4096) { emit(256); table.Clear(); size = 9; }
            else
            {
                if (next == 1 << size) size++;
                table.Add(pair, next);
            }
            prefix = pixel;
        }
        emit(prefix);
        if (258 + table.Count == 1 << size && size < 12) size++;
        emit(257);
        if (bits > 0) data.Add((byte)buffer);
        var bytes = data.ToArray();
        for (int i = 0; i < bytes.Length; i += 255)
        {
            int n = Math.Min(255, bytes.Length - i);
            writer.Write((byte)n);
            writer.Write(bytes, i, n);
        }
        writer.Write((byte)0);
    }
}
