using System;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DayDayCat
{
    // Device-independent coordinates on a 432 x 304 stage. The packed
    // exposure is cropped for decoding; the crop is not a camera movement.
    sealed class CatFrame
    {
        public readonly BitmapSource Image;
        public readonly int X, Y, Width, Height;
        public CatFrame(BitmapSource image, int x, int y, int width, int height)
        {
            Image = image;
            X = x; Y = y; Width = width; Height = height;
        }
    }

    sealed class CatFilm
    {
        const int Chunk = 12;
        readonly byte[] data;
        readonly int[] offsets;
        readonly ushort[] timeline;
        readonly CatFrame[] frames;
        readonly bool prefetch;
        int scheduled = -1;
        // BitmapSource.Create copies its input. Reuse the large buffers on
        // each decoder thread instead of allocating on every display tick.
        [ThreadStatic] static byte[] pixelBuffer;
        [ThreadStatic] static byte[] alphaBuffer;

        public int Count { get { return timeline.Length; } }
        public int Duration { get { return (int)Math.Round(Count * 1000.0 / 60); } }

        public static CatFrame Rest(string breed)
        {
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(breed + ".Rest.png"))
            {
                var png = new PngBitmapDecoder(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                var image = new FormatConvertedBitmap(png.Frames[0], PixelFormats.Pbgra32, null, 0);
                image.Freeze();
                return new CatFrame(image, 144, 176, 144, 128);
            }
        }

        public CatFilm(string name, CatFrame rest = null, bool prepare = false)
        {
            var assembly = Assembly.GetExecutingAssembly();
            using (var reader = new BinaryReader(assembly.GetManifestResourceStream(name + ".motion")))
            {
                var stream = reader.BaseStream;
                if (reader.ReadInt32() != 0x31435444) throw new InvalidDataException(name);
                int unique = reader.ReadInt32(), count = reader.ReadInt32();
                if (unique < 1 || unique > 4096 || count < 3 || count > 8192) throw new InvalidDataException(name);
                frames = new CatFrame[unique+1];
                frames[0] = rest ?? Rest(name.Split('.')[0]);
                offsets = new int[unique+1];
                // One immutable buffer per active action. JPEG and alpha planes
                // are separately seekable, including during the recovery.
                data = reader.ReadBytes(checked((int)(stream.Length - stream.Position - 2*count)));
                int pos = 0;
                for (int i = 1; i <= unique; i++)
                {
                    offsets[i] = pos;
                    pos += 8;
                    pos = checked(pos + 4 + BitConverter.ToInt32(data, pos));
                    pos = checked(pos + 4 + BitConverter.ToInt32(data, pos));
                }
                if (pos != data.Length) throw new InvalidDataException(name);
                timeline = new ushort[count];
                for (int i = 0; i < count; i++)
                {
                    timeline[i] = reader.ReadUInt16();
                    if (timeline[i] > unique) throw new InvalidDataException(name);
                }
                if (timeline[0] != 0 || timeline[count-1] != 0) throw new InvalidDataException(name);
            }
            prefetch = prepare;
            if (prefetch) Warm(0);
        }

        CatFrame Decode(int id)
        {
            var cached = Volatile.Read(ref frames[id]);
            if (cached != null) return cached;
            int k = offsets[id];
            int x = BitConverter.ToUInt16(data,k), y = BitConverter.ToUInt16(data,k+2);
            int w = BitConverter.ToUInt16(data,k+4), h = BitConverter.ToUInt16(data,k+6);
            if (w == 0 || h == 0 || x+w > 648 || y+h > 456) throw new InvalidDataException();
            int n = BitConverter.ToInt32(data,k+8);
            int length = w*h;
            if (pixelBuffer == null || pixelBuffer.Length < 4*length)
                pixelBuffer = new byte[4*length];
            var pixels = pixelBuffer;
            using (var jpg = new MemoryStream(data, k+12, n, false))
            using (var rgb = new System.Drawing.Bitmap(jpg))
            {
                // Dispose the native decoder immediately. Only the frozen
                // premultiplied bitmap crosses from the worker into WPF.
                if (rgb.Width != w || rgb.Height != h) throw new InvalidDataException();
                var bits = rgb.LockBits(new System.Drawing.Rectangle(0,0,w,h),
                    System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
                try { System.Runtime.InteropServices.Marshal.Copy(bits.Scan0,pixels,0,4*length); }
                finally { rgb.UnlockBits(bits); }
            }
            if (alphaBuffer == null || alphaBuffer.Length < length) alphaBuffer = new byte[length];
            var alpha = alphaBuffer;
            int start = k+12+n;
            using (var ms = new MemoryStream(data, start+4, BitConverter.ToInt32(data,start), false))
            using (var zip = new DeflateStream(ms, CompressionMode.Decompress))
                for (int p = 0; p < length; )
                {
                    int read = zip.Read(alpha,p,length-p);
                    if (read == 0) throw new EndOfStreamException();
                    p += read;
                }
            for (int p = 0, i = 0; i < length; i++, p+=4)
            {
                int a = pixels[p+3] = alpha[i];
                if (a == 255) continue;
                if (a == 0) pixels[p] = pixels[p+1] = pixels[p+2] = 0;
                else for (int c = p; c < p+3; c++) pixels[c] = (byte)((pixels[c]*a+127)/255);
            }
            var source = BitmapSource.Create(w,h,144,144,PixelFormats.Pbgra32,null,pixels,w*4);
            source.Freeze();
            var result = new CatFrame(source,x*2/3,y*2/3,w*2/3,h*2/3);
            return Interlocked.CompareExchange(ref frames[id], result, null) ?? result;
        }

        void Warm(int begin)
        {
            for (int i = begin; i < Math.Min(begin+Chunk, Count); i++) Decode(timeline[i]);
        }

        public CatFrame At(double milliseconds)
        {
            int i = Math.Max(0, Math.Min(Count-1,(int)Math.Floor(milliseconds * .06 + .5)));
            if (scheduled != i/Chunk)
            {
                int begin = (scheduled = i/Chunk) * Chunk;
                // Keep a small rolling window. Reverse sections reuse the
                // same immutable source records, even after cache eviction.
                for (int j = Math.Max(0,begin-2*Chunk); j < begin-Chunk; j++)
                    if (timeline[j] != 0) Interlocked.Exchange(ref frames[timeline[j]], null);
                if (prefetch && begin+Chunk < Count) Task.Run(() => Warm(begin+Chunk));
            }
            return Decode(timeline[i]);
        }
    }
}
