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
        public readonly int X, Y, Width, Height, Id;
        public CatFrame(BitmapSource image, int x, int y, int width, int height, int id = 0)
        {
            Image = image;
            Id = id;
            X = x; Y = y; Width = width; Height = height;
        }
    }

    sealed class CatFilm
    {
        const int Chunk = 12;
        readonly string resource;
        readonly int[] offsets;
        readonly ushort[] timeline;
        readonly CatFrame seated;
        // Three batches, bounded even after seeking or reversing direction.
        readonly CatFrame[] frames = new CatFrame[3*Chunk];
        readonly bool prefetch;
        int scheduled = -1;
        // BitmapSource.Create copies its input. Reuse the large buffers on
        // each decoder thread instead of allocating on every display tick.
        [ThreadStatic] static int[] pixelBuffer;
        [ThreadStatic] static byte[] alphaBuffer;
        [ThreadStatic] static byte[] recordBuffer;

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
            resource = name + ".motion";
            seated = rest ?? Rest(name.Split('.')[0]);
            using (var reader = new BinaryReader(Assembly.GetExecutingAssembly().GetManifestResourceStream(resource)))
            {
                var stream = reader.BaseStream;
                if (reader.ReadInt32() != 0x31435444) throw new InvalidDataException(name);
                int unique = reader.ReadInt32(), count = reader.ReadInt32();
                if (unique < 1 || unique > 4096 || count < 3 || count > 8192) throw new InvalidDataException(name);
                offsets = new int[unique+2];
                // The resource is already mapped into the process. Index it
                // in place instead of copying several MiB into the managed heap.
                long end = stream.Length - 2*count;
                for (int i = 1; i <= unique; i++)
                {
                    offsets[i] = checked((int)stream.Position);
                    stream.Seek(8, SeekOrigin.Current);
                    for (int plane = 0; plane < 2; plane++)
                    {
                        int size = reader.ReadInt32();
                        if (size <= 0 || size > end - stream.Position) throw new InvalidDataException(name);
                        stream.Seek(size, SeekOrigin.Current);
                    }
                }
                if (stream.Position != end) throw new InvalidDataException(name);
                offsets[unique+1] = checked((int)end);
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
            if (id == 0) return seated;
            int slot = id % frames.Length;
            var cached = Volatile.Read(ref frames[slot]);
            if (cached != null && cached.Id == id) return cached;
            int size = offsets[id+1] - offsets[id];
            if (recordBuffer == null || recordBuffer.Length < size)
                recordBuffer = new byte[(size+4095) & ~4095];
            var data = recordBuffer;
            // A private cursor keeps prefetch and foreground seeks independent.
            using (var input = Assembly.GetExecutingAssembly().GetManifestResourceStream(resource))
            {
                input.Position = offsets[id];
                for (int p = 0; p < size; )
                {
                    int read = input.Read(data,p,size-p);
                    if (read == 0) throw new EndOfStreamException();
                    p += read;
                }
            }
            int x = BitConverter.ToUInt16(data,0), y = BitConverter.ToUInt16(data,2);
            int w = BitConverter.ToUInt16(data,4), h = BitConverter.ToUInt16(data,6);
            if (w == 0 || h == 0 || x+w > 648 || y+h > 456) throw new InvalidDataException();
            int n = BitConverter.ToInt32(data,8);
            int length = w*h;
            if (pixelBuffer == null || pixelBuffer.Length < length)
                pixelBuffer = new int[length];
            var pixels = pixelBuffer;
            using (var jpg = new MemoryStream(data, 12, n, false))
            using (var rgb = new System.Drawing.Bitmap(jpg))
            {
                // Dispose the native decoder immediately. Only the frozen
                // premultiplied bitmap crosses from the worker into WPF.
                if (rgb.Width != w || rgb.Height != h) throw new InvalidDataException();
                var bits = rgb.LockBits(new System.Drawing.Rectangle(0,0,w,h),
                    System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
                try { System.Runtime.InteropServices.Marshal.Copy(bits.Scan0,pixels,0,length); }
                finally { rgb.UnlockBits(bits); }
            }
            if (alphaBuffer == null || alphaBuffer.Length < length) alphaBuffer = new byte[length];
            var alpha = alphaBuffer;
            int start = 12+n;
            using (var ms = new MemoryStream(data, start+4, BitConverter.ToInt32(data,start), false))
            using (var zip = new DeflateStream(ms, CompressionMode.Decompress))
                for (int p = 0; p < length; )
                {
                    int read = zip.Read(alpha,p,length-p);
                    if (read == 0) throw new EndOfStreamException();
                    p += read;
                }
            // On Windows one little-endian word holds B,G,R,A. Most of the
            // crop is fully transparent or opaque, needing just one write.
            for (int i = 0; i < length; i++)
            {
                int a = alpha[i];
                if (a == 0) pixels[i] = 0;
                else if (a == 255) pixels[i] |= unchecked((int)0xff000000);
                else
                {
                    int rgb = pixels[i];
                    int red = (((rgb >> 16) & 255)*a+127)/255;
                    int green = (((rgb >> 8) & 255)*a+127)/255;
                    int blue = ((rgb & 255)*a+127)/255;
                    pixels[i] = (a << 24) | (red << 16) | (green << 8) | blue;
                }
            }
            var source = BitmapSource.Create(w,h,144,144,PixelFormats.Pbgra32,null,pixels,w*4);
            source.Freeze();
            var result = new CatFrame(source,x*2/3,y*2/3,w*2/3,h*2/3,id);
            Volatile.Write(ref frames[slot], result);
            return result;
        }

        void Warm(int begin)
        {
            for (int i = begin; i < Math.Min(begin+Chunk, Count); i++) Decode(timeline[i]);
        }

        public CatFrame At(double milliseconds)
        {
            int i = Math.Max(0, Math.Min(Count-1,(int)Math.Floor(milliseconds * .06 + .5)));
            if (prefetch && scheduled != i/Chunk)
            {
                int begin = (scheduled = i/Chunk) * Chunk;
                if (begin+Chunk < Count) Task.Run(() => Warm(begin+Chunk));
            }
            return Decode(timeline[i]);
        }
    }
}
