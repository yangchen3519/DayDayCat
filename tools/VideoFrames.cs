using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

// Offline importer for BGRA video frames on a green cyclorama. The key is
// calculated before downsampling. Keep the alpha PNGs as lossless masters.
static class VideoFrames
{
    static int Clamp(int n) { return Math.Max(0,Math.Min(255,n)); }

    static int Main(string[] args)
    {
        if (args.Length!=5)
        {
            Console.Error.WriteLine("VideoFrames raw.bgra width height output-directory fps");
            return 2;
        }
        int w=Int32.Parse(args[1]),h=Int32.Parse(args[2]);
        string root=args[3];
        int fps=Int32.Parse(args[4]);
        if(fps<1 || fps>120) throw new ArgumentOutOfRangeException("fps");
        int ticks=0;
        Directory.CreateDirectory(root);
        var raw=new byte[checked(w*h*4)];
        var film=new FilmGif();
        int count=0; double worst=0;
        using(var stream=File.OpenRead(args[0]))
        using(var image=new Bitmap(w,h,PixelFormat.Format32bppArgb))
        {
            if (stream.Length==0 || stream.Length%raw.Length!=0) throw new InvalidDataException("Incomplete video");
            while(stream.Position<stream.Length)
            {
                int n=0;
                while(n<raw.Length)
                {
                    int len=stream.Read(raw,n,raw.Length-n);
                    if(len==0) throw new EndOfStreamException();
                    n+=len;
                }
                int border=0;
                for(int i=0;i<raw.Length;i+=4)
                {
                    int b=raw[i],g=raw[i+1],r=raw[i+2];
                    int green=g-Math.Max(r,b);
                    double amount=Math.Max(0,Math.Min(1,(green-7)/62.0));
                    amount=amount*amount*(3-2*amount);
                    int a=Clamp((int)Math.Round(255*(1-amount)));
                    if(a<=3) raw[i]=raw[i+1]=raw[i+2]=raw[i+3]=0;
                    else
                    {
                        raw[i+3]=(byte)a;
                        raw[i+1]=(byte)Math.Min(g,(r+b)/2+8);
                        if(a<250)
                        {
                            raw[i]=(byte)Clamp((b*255-(255-a)*89)/a);
                            raw[i+2]=(byte)Clamp((r*255-(255-a)*48)/a);
                            raw[i+1]=(byte)Clamp(Math.Min(g,(raw[i]+raw[i+2])/2+3));
                        }
                    }
                    int p=i/4;
                    if(a>100 && (p<w||p>=w*(h-1)||p%w==0||p%w==w-1)) border++;
                }
                worst=Math.Max(worst,(double)border/(2*w+2*h));
                var bits=image.LockBits(new Rectangle(0,0,w,h),ImageLockMode.WriteOnly,PixelFormat.Format32bppArgb);
                Marshal.Copy(raw,0,bits.Scan0,raw.Length);
                image.UnlockBits(bits);
                image.Save(Path.Combine(root,count.ToString("D4")+".png"),ImageFormat.Png);
                using(var thumb=new Bitmap(213,189))
                {
                    using(var g=Graphics.FromImage(thumb))
                    {
                        g.InterpolationMode=InterpolationMode.HighQualityBicubic;
                        g.PixelOffsetMode=PixelOffsetMode.Half;
                        float scale=Math.Min(213f/w,189f/h);
                        g.DrawImage(image,(213-w*scale)/2,(189-h*scale)/2,w*scale,h*scale);
                    }
                    // Round cumulative presentation timestamps. Browser GIF
                    // decoders clamp a 1 cs delay, so skip surplus frames above
                    // 50 Hz. Every source frame remains in the PNG sequence.
                    int end=(int)Math.Round((count+1)*100.0/fps);
                    if(end-ticks>=2) { film.Add(thumb,end-ticks); ticks=end; }
                }
                count++;
            }
        }
        film.Save(Path.Combine(root,"Ball.gif"));
        Console.WriteLine("Decoded {0} frames. Highest opaque border fraction: {1:P2}",count,worst);
        return 0;
    }
}
