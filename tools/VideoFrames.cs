using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Collections.Generic;

// Offline importer for BGRA video frames on a green cyclorama. The key is
// calculated before downsampling. Keep the alpha PNGs as lossless masters.
static class VideoFrames
{
    static int Clamp(int n) { return Math.Max(0,Math.Min(255,n)); }

    static int Main(string[] args)
    {
        if (args.Length==3 && args[0]=="--steady-pounce")
        {
            SteadyPounce(args[1],args[2]);
            return 0;
        }
        if (args.Length!=4 && args.Length!=5)
        {
            Console.Error.WriteLine("VideoFrames raw.bgra width height output-directory [fps]");
            return 2;
        }
        int w=Int32.Parse(args[1]),h=Int32.Parse(args[2]);
        string root=args[3];
        int fps=args.Length==5?Int32.Parse(args[4]):60;
        if(fps<1 || fps>120) throw new ArgumentOutOfRangeException("fps");
        Directory.CreateDirectory(root);
        var raw=new byte[checked(w*h*4)];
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
                count++;
            }
        }
        Console.WriteLine("Decoded {0} frames at {1} fps. Highest opaque border fraction: {2:P2}",count,fps,worst);
        return 0;
    }

    // Work on the native 24 Hz plate, before motion interpolation or keying.
    // Only lighting statistics cross time here, never paw or ball pixels.
    sealed class Plate
    {
        public readonly byte[] Pixels=new byte[768*576*4];
        public double Mean, Contrast;

        public void Measure()
        {
            long count=0,sum=0,squares=0;
            for(int i=0;i<Pixels.Length;i+=4)
            {
                int b=Pixels[i],g=Pixels[i+1],r=Pixels[i+2];
                if(g-Math.Max(r,b)>12 || (r-g>55 && r-b>60))continue;
                int light=(r+2*g+b+2)/4;
                count++; sum+=light; squares+=light*light;
            }
            if(count<4000)throw new InvalidDataException("Cat missing from pounce plate");
            Mean=sum/(double)count;
            Contrast=Math.Sqrt(Math.Max(1,squares/(double)count-Mean*Mean));
        }

        public void Write(Stream output,double mean,double contrast)
        {
            // Pull isolated highlights down. Never sharpen soft exposures.
            double gain=Math.Min(1,Math.Max(.83,.97*contrast/Contrast));
            double shift=Math.Max(-12,Math.Min(12,mean-Mean));
            var lut=new byte[256];
            for(int i=0;i<256;i++)lut[i]=(byte)Clamp((int)Math.Round((i-Mean)*gain+Mean+shift));
            for(int i=0;i<Pixels.Length;i+=4)
            {
                int b=Pixels[i],g=Pixels[i+1],r=Pixels[i+2];
                int green=g-Math.Max(r,b);
                if(green>70)
                {
                    Pixels[i]=89; Pixels[i+1]=195; Pixels[i+2]=48;
                    continue;
                }
                if(r-g>55 && r-b>60)continue;
                int weight=Math.Max(0,green-12);
                Pixels[i]=(byte)((lut[b]*(58-weight)+89*weight+29)/58);
                Pixels[i+1]=(byte)((lut[g]*(58-weight)+195*weight+29)/58);
                Pixels[i+2]=(byte)((lut[r]*(58-weight)+48*weight+29)/58);
            }
            output.Write(Pixels,0,Pixels.Length);
        }
    }

    static void SteadyPounce(string input,string output)
    {
        const int radius=8;
        using(var src=File.OpenRead(input))
        using(var dst=new FileStream(output,FileMode.CreateNew,FileAccess.Write))
        {
            var frames=new Queue<Plate>();
            int tick=0;
            if(src.Length!=137L*768*576*4)throw new InvalidDataException("Expected 137 frames of 768 x 576 BGRA");
            for(int n=0;n<137+radius;n++)
            {
                if(n<137)
                {
                    var f=new Plate();
                    for(int i=0;i<f.Pixels.Length;)
                    {
                        int read=src.Read(f.Pixels,i,f.Pixels.Length-i);
                        if(read==0)throw new EndOfStreamException();
                        i+=read;
                    }
                    f.Measure();
                    frames.Enqueue(f);
                }
                if(n<radius)continue;
                double mean=0,contrast=0,weight=0;
                int pos=0;
                Plate current=null;
                foreach(var f in frames)
                {
                    int distance=Math.Abs(tick-pos++);
                    if(distance==0)current=f;
                    double w=radius+1-distance;
                    mean+=f.Mean*w; contrast+=f.Contrast*w; weight+=w;
                }
                current.Write(dst,mean/weight,contrast/weight);
                if(tick==radius)frames.Dequeue();
                else tick++;
            }
        }
    }
}
