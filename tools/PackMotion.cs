// Offline packer for the reviewed transparent takes. One record per
// unique exposure, with a separate timeline so recovery doesn't duplicate it.
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Drawing2D;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

partial class PackMotion
{
    const int W = 648, H = 456; // stage at 144 dpi
    const PixelFormat Format = PixelFormat.Format32bppPArgb;
    static readonly ImageCodecInfo Jpeg = ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == ImageFormat.Jpeg.Guid);
    static readonly string[] Breeds = "Calico Ragdoll Siamese Tabby Blue Ginger Tuxedo Black Bangs".Split(' ');
    static readonly string[] Actions = "Blink Pet Eat Wand Ball Stretch Wash Nap Knock".Split(' ');
    static int Limit(int n) { return n < 0 ? 0 : n > 255 ? 255 : n; }
    static double Smooth(double t) { t = Math.Min(1, Math.Max(0, t)); return t*t*(3-2*t); }

    // Coordinates use the same optical centre and paw line as the masters.
    // Original artwork is also sampled directly at 2x for the idle portrait.
    static void Paint(Bitmap source, Bitmap dest, int side, double x, double y, double w, double h)
    {
        using (var g = Graphics.FromImage(dest))
        {
            g.CompositingMode = CompositingMode.SourceCopy;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.DrawImage(source, new RectangleF((float)x,(float)y,(float)w,(float)h),
                new RectangleF(0,0,side==0?source.Width:side,side==0?source.Height:side), GraphicsUnit.Pixel);
        }
    }

    static byte[] Pixels(Bitmap image)
    {
        var bits=image.LockBits(new Rectangle(0,0,W,H),ImageLockMode.ReadOnly,Format);
        var data=new byte[4*W*H];
        Marshal.Copy(bits.Scan0,data,0,data.Length);
        image.UnlockBits(bits);
        return data;
    }

    static byte[] Seated(string breed, string path)
    {
        using (var src=new Bitmap(Path.Combine("assets","cats",breed+".png")))
        using (var poster=new Bitmap(288,256,Format))
        using (var frame=new Bitmap(W,H,Format))
        {
            int side=breed=="Calico"?627:512;
            Paint(src,poster,side,21,256-246.93,246,246);
            poster.SetResolution(192,192);
            if(!File.Exists(path)) poster.Save(path,ImageFormat.Png);
            Paint(src,frame,side,W*.5-92.25,H-185.1975,184.5,184.5);
            return Pixels(frame);
        }
    }

    static byte[] Read(string path, string action, bool wideBow=false)
    {
        bool ball=action=="Ball", wand=action=="Wand", bowl=action=="Eat"||action=="Knock";
        double height=ball?214:wand?324:wideBow?436*5.0/6:436;
        double s=184.5/height, centre=ball?378:wand?426:bowl?436:wideBow?64+382*5.0/6:382;
        double baseline=wideBow?86+524*5.0/6:524;
        using(var source=new Bitmap(path))
        using(var output=new Bitmap(W,H,Format))
        {
            Paint(source,output,0,W*.5-centre*s,H-9-(baseline-.045*height)*s,(ball?652:768)*s,576*s);
            var data=Pixels(output);
            // Re-taper a tail tip if it brushed the top of the camera frame.
            if(action=="Stretch" && !wideBow) RoundTip(data,(int)Math.Round(H-9-(baseline-.045*height)*s));
            return data;
        }
    }

    // Work in stage pixels. The keyed source sometimes loses the fine string,
    // and it can lose the red half of the tassel when the feather turns over.
    // Track the solid shaft and the blue feather independently. The tie is
    // allowed to move, but never to end on a transparent pixel or on a paw.
    sealed class Wand
    {
        public byte[] Pixels;
        public PointF Base, Tip, Tie;
        public int BlueCount;
        public bool Shaft;
        public bool Reliable { get { return Shaft && BlueCount>=60; } }

        public Wand(byte[] pixels)
        {
            Pixels=pixels;
            // Fit the wooden handle, stopping at the first gap along it.
            // A nearly vertical strand beyond the ferrule must not shift
            // the measured endpoint down the string.
            double y=174,sx=0,sy=0,sxx=0,sxy=0;
            int area=0,columns=0,last=0;
            for(int x=84;x<=193;x++)
            {
                int n=0,sum=0;
                for(int row=(int)y-17;row<=(int)y+17;row++)
                {
                    int k=(row*W+x)*4;
                    if(pixels[k+3]<120 || pixels[k+2]<90 || pixels[k+2]-pixels[k]<38)continue;
                    n++;sum+=row;
                }
                if(n<2)
                {
                    if(last>=135 && x-last>=2)break;
                    continue;
                }
                double center=sum/(double)n;
                if(last>=135 && Math.Abs(center-y)>3)break;
                area+=n;
                y=center;
                last=x;
                columns++;
                sx+=x;sy+=y;sxx+=x*x;sxy+=x*y;
            }
            Shaft=area>=210 && last>=149 && columns>38;
            if(columns>3)
            {
                double slope=(columns*sxy-sx*sy)/(columns*sxx-sx*sx);
                double origin=(sy-slope*sx)/columns;
                Tip=new PointF(last,(float)(origin+last*slope));
                Base=new PointF(82,(float)(origin+82*slope));
                if(Base.Y<90 || Base.Y>222 || Tip.Y<167 || Tip.Y>275)Shaft=false;
            }
            double nearest=double.MaxValue;
            for(int row=200;row<394;row++)
                for(int x=110;x<247;x++)
                {
                    int p=4*(row*W+x);
                    if(pixels[p+3]<118 || pixels[p]-pixels[p+2]<31 || pixels[p]-pixels[p+1]<10)continue;
                    BlueCount++;
                    if(pixels[p+3]<180 || pixels[p-1]<128 || pixels[p+7]<128)continue;
                    double dx=x-Tip.X,dy=row-Tip.Y;
                    double score=dx*dx+dy*dy;
                    // Prefer the junction between the two colours, when visible.
                    if(score>nearest+1600)continue;
                    bool seam=false;
                    for(int v=-8;v<=8 && !seam;v+=2)for(int u=-8;u<=8;u+=2)
                    {
                        int q=p+4*(v*W+u);
                        if(pixels[q+3]>145 && pixels[q+2]-pixels[q+1]>50 && pixels[q+2]-pixels[q]>50)
                        { seam=true; break; }
                    }
                    if(seam)score-=1600;
                    if(score<nearest) { nearest=score; Tie=new PointF(x,row); }
                }
            if(Tie.IsEmpty)BlueCount=0;
        }

        static PointF Mix(PointF a,PointF b,double t)
        {
            return new PointF((float)(a.X+t*(b.X-a.X)),(float)(a.Y+t*(b.Y-a.Y)));
        }

        // At the top of a fast swing a few frames of the matte are missing.
        // Use a clear exposure of the same tassel from this take, positioned
        // at the interpolated binding. Never blend two widely separated lures.
        public void Repair(Wand left,Wand right,double t,bool nearPaw,Wand donor)
        {
            if(!Shaft || BlueCount<60)
            {
                Base=Mix(left.Base,right.Base,t);
                Tip=Mix(left.Tip,right.Tip,t);
            }
            if(BlueCount>=60)return;
            Tie=Mix(left.Tie,right.Tie,t);
            int dx=(int)Math.Round(donor.Tie.X-Tie.X);
            int dy=(int)Math.Round(donor.Tie.Y-Tie.Y);
            for(int y=146;y<396;y++)for(int x=80;x<280;x++)
            {
                // The ear and withdrawing paw are outside the swept arc.
                if((y>=296 && x>=210) || (y>333 && x>203))continue;
                if(nearPaw && x>=226 && y>=284)continue;
                if(!nearPaw && x>=216 && y>=276)
                {
                    // A plume crosses the Siamese ear on the way up.
                    if(y>=285 && (t<.15 || t>=.9))continue;
                    int p=4*(y*W+x);
                    if(x>=238 && Pixels[p]<=Pixels[p+2]+5)continue;
                }
                if(nearPaw && y>=353 && x>175 && left.Pixels[4*(W*y+x)+3]>32)continue;
                int k=4*(W*y+x);
                int sx=x+dx,sy=y+dy;
                if(sx<104 || sx>215 || sy<184 || sy>=395 ||
                   sx<donor.Tie.X-62 || sx>donor.Tie.X+33 ||
                   sy<donor.Tie.Y-38 || sy>donor.Tie.Y+62)
                    Array.Clear(Pixels,k,4);
                else Buffer.BlockCopy(donor.Pixels,4*(W*sy+sx),Pixels,k,4);
            }
        }

        // Erase residual one-pixel strings before temporal interpolation.
        // Wide spans (feathers, paws and the handle itself) are preserved.
        public void ClearFilament()
        {
            // The shaft and cord move as a single assembly. Clear old
            // coverage, including motion-blurred slivers near the rod tip.
            for(int x=79;x<Tip.X+6;x++)
            {
                double axis=Base.Y+(Tip.Y-Base.Y)*(x-Base.X)/(Tip.X-Base.X);
                int range=Shaft?6:22;
                for(int y=Math.Max(143,(int)axis-range);y<=axis+range;y++)
                {
                    int p=4*(W*y+x);
                    if(Pixels[p]>Pixels[p+2]+10)continue;
                    Array.Clear(Pixels,p,4);
                }
            }
            for(int y=Math.Max(165,(int)Tip.Y-6);y<=Math.Max(Tie.Y+12,Tip.Y+10) && y<390;y++)
            {
                int first=0;
                for(int x=108;x<226;x++)
                {
                    int p=4*(y*W+x);
                    if(Pixels[p+3]>=9) { if(first==0)first=x;continue; }
                    if(first>0 && x-first<=5)Array.Clear(Pixels,p-(x-first)*4,(x-first)*4);
                    first=0;
                }
            }
        }

        // Render exactly one antialiased cord AFTER the 48 -> 60 conversion,
        // so a fast swing cannot average two thin strands into a broken one.
        // Use premultiplied destination-over to keep the paw in front.
        static void Stroke(byte[] data,PointF a,PointF b,double radius,int r,int g,int blue)
        {
            double vx=b.X-a.X,vy=b.Y-a.Y,len=Math.Max(1,vx*vx+vy*vy);
            int pad=(int)Math.Ceiling(radius+1);
            for(int y=(int)Math.Min(a.Y,b.Y)-pad;y<=Math.Max(a.Y,b.Y)+pad;y++)
                for(int x=(int)Math.Min(a.X,b.X)-pad;x<=Math.Max(a.X,b.X)+pad;x++)
                {
                    double t=Math.Min(1,Math.Max(0,((x-a.X)*vx+(y-a.Y)*vy)/len));
                    double dx=x-a.X-t*vx,dy=y-a.Y-t*vy;
                    double d=Math.Sqrt(dx*dx+dy*dy);
                    if(d>=radius+.6)continue;
                    int k=4*(W*y+x);
                    int alpha=(int)Math.Round((255-data[k+3])*.96*Smooth((radius+.6-d)/1.2));
                    data[k]+=(byte)(blue*alpha/255);
                    data[k+1]+=(byte)(g*alpha/255);
                    data[k+2]+=(byte)(r*alpha/255);
                    data[k+3]+=(byte)alpha;
                }
        }

        static void Highlight(byte[] pixels,PointF a,PointF b)
        {
            for(int x=(int)a.X+1;x<b.X;x++)
            {
                double y=a.Y+(b.Y-a.Y)*(x-a.X)/(b.X-a.X);
                for(int j=(int)y-1;j<=(int)y+2;j++)
                {
                    int k=(j*W+x)*4;
                    int light=(int)(Smooth(1-Math.Abs(j-y)/2.1)*pixels[k+3]*.30);
                    pixels[k]=(byte)Limit(pixels[k]+light/4);
                    pixels[k+1]=(byte)Limit(pixels[k+1]+light*3/4);
                    pixels[k+2]=(byte)Limit(pixels[k+2]+light);
                }
            }
        }

        public static byte[] Draw(Wand a,Wand b,double t)
        {
            var pixels=t==0?(byte[])a.Pixels.Clone():Join(a.Pixels,b.Pixels,t,false);
            var tip=Mix(a.Tip,b.Tip,t);
            var tie=Mix(a.Tie,b.Tie,t);
            // At high angular speed the tips can move by more than a feather
            // width between samples. Snap the binding into the visible plume.
            double best=double.MaxValue;
            var end=tie;
            for(int y=(int)tie.Y-32;y<=tie.Y+32;y++)
                for(int x=(int)tie.X-32;x<=tie.X+32;x++)
                {
                    int k=4*(W*y+x);
                    if(pixels[k+3]<110 || pixels[k]-pixels[k+2]<24 || pixels[k]-pixels[k+1]<6)continue;
                    double dx=x-tie.X,dy=y-tie.Y;
                    double score=dx*dx+dy*dy+(255-pixels[k+3])*.20;
                    if(score<best){best=score;end=new PointF(x,y);}
                }
            var start=Mix(a.Base,b.Base,t);
            if(start.Y<157)
            {
                double f=(157-start.Y)/(tip.Y-start.Y);
                start=Mix(start,tip,f);
            }
            Stroke(pixels,start,tip,2.48,121,65,31);
            var highlightStart=start;highlightStart.Y-=.8f;
            var highlightEnd=tip;highlightEnd.Y-=.8f;
            Highlight(pixels,highlightStart,highlightEnd);
            Stroke(pixels,tip,end,1.16,72,50,36);
            Stroke(pixels,end,end,2.45,151,99,43);
            return pixels;
        }
    }

    static void PackWand(string[] files,string breed,byte[] rest,Action<byte[]> add)
    {
        // At the fastest turn these short spans of the 48 Hz mattes
        // lose both plumes. Use the intact bindings on either side.
        bool nearPaw=breed=="Ginger";
        int[] turn={159,150,130,119,109,99,91,88,85};
        Func<int,Wand> load=i=>{
            var w=new Wand(Read(files[i],"Wand"));
            if(((nearPaw || breed=="Siamese") && i>=73 && i<=81) ||
               ((breed=="Tabby" || breed=="Calico") && i==73))
                w.BlueCount=0;
            return w;
        };
        var a=load(0);
        if(!a.Reliable)throw new InvalidDataException("Wand missing in opening frame");
        a.ClearFilament();
        var first=Wand.Draw(a,a,0);
        for(int i=1;i<=14;i++)add(Join(rest,first,i/14.0));
        int tick=1;
        for(int i=1;i<files.Length;)
        {
            var pending=new List<Wand>();
            do {pending.Add(load(i+pending.Count));}
            while(!pending.Last().Reliable && i+pending.Count<files.Length && pending.Count<12);
            var next=pending.Last();
            if(!next.Reliable)throw new InvalidDataException("Wand track lost at "+files[i]);
            next.ClearFilament();
            for(int j=0;j<pending.Count-1;j++)
            {
                double t=(j+1.0)/pending.Count;
                Wand donor=a;
                if(i==73 && pending.Count==10)
                {
                    // The return swing contains the same rotation in the
                    // opposite direction. Use only its unobstructed plume.
                    donor=load(turn[j]);
                    donor.ClearFilament();
                }
                pending[j].Repair(a,next,t,nearPaw,donor);
            }
            foreach(var b in pending)
            {
                if(b!=next)b.ClearFilament();
                while(tick*4<=i*5)
                {
                    add(Wand.Draw(a,b,tick*4.0/5-(i-1)));
                    tick++;
                }
                a=b;
                i++;
            }
        }
        var end=Wand.Draw(a,a,0);
        if((files.Length-1)*5%4!=0)add(end);
        for(int i=1;i<=16;i++)add(Join(end,rest,i/17.0));
    }

    static void RoundTip(byte[] data,int top)
    {
        int a=W,b=-1;
        for(int x=0;x<W;x++)
            if(data[4*((top+1)*W+x)+3]>140) {a=Math.Min(x,a);b=x;}
        if(b<=a || b-a>40) return;
        double r=(b-a+1)*.5;
        for(int y=top-1;y<top+r;y++)
            for(int x=a-2;x<=b+2;x++)
            {
                double dx=x-(a+b)*.5,dy=y-top-r;
                double amount=Smooth((r+1-Math.Sqrt(dx*dx+dy*dy))*.5);
                int p=(y*W+x)*4;
                for(int c=0;c<4;c++) data[p+c]=(byte)(amount*data[p+c]);
            }
    }

    // Blend only registered, near-identical poses. For the food actions the
    // bowl appears on the floor before the cat starts moving.
    static byte[] Join(byte[] a, byte[] b, double t, bool ease=true)
    {
        int q=(int)Math.Round(256*(ease?Smooth(t):t));
        var dst=new byte[a.Length];
        for(int i=0;i<a.Length;i+=4)
            if((a[i+3]|b[i+3])!=0)
                for(int c=i;c<i+4;c++)dst[c]=(byte)((a[c]*(256-q)+b[c]*q+128)>>8);
        return dst;
    }

    static void Sample(byte[] pixels,double x,double y,byte[] dst,int k)
    {
        if(x<0 || x>=W-1 || y<0 || y>=H-1){Array.Clear(dst,k,4);return;}
        int i=(int)x,j=(int)y,p=4*(j*W+i);
        double a=x-i,b=y-j;
        for(int c=0;c<4;c++,p++)
            dst[k+c]=(byte)Math.Round((pixels[p]*(1-a)+pixels[p+4]*a)*(1-b)+
                (pixels[p+4*W]*(1-a)+pixels[p+4*W+4]*a)*b);
    }

    // Correct only the free-flight and free-roll portions of the shot.
    // Track the actual ball at the two unobstructed frames around contact.
    // The generated paws, catch, pin and release stay in chronological order.
    sealed class Yarn
    {
        // First clean separation at 48 Hz and leftmost clear floor width
        // for each of the nine reviewed takes, in Breeds order.
        static readonly int[] Release = {209,143,208,174,208,166,196,172,216};
        static readonly int[] FloorWidth = {181,156,167,168,172,137,167,166,184};
        // Reviewed 60 Hz plates use their own approach, release and free
        // floor limits. These indices refer to the take before the idle fade.
        static readonly int[] Arrival60 = {60,70,55,60,60,65,60,58,57};
        static readonly int[] Release60 = {255,190,255,195,252,202,231,185,265};
        static readonly int[] Floor60 = {178,130,170,100,191,153,189,164,171};
        readonly int fps;
        readonly bool tabby;
        readonly int approach,release,clear;
        readonly byte[] first,last,withdrawn;
        readonly PointF air,ground;
        readonly double radiusIn,radiusOut;

        public Yarn(string[] files,int breed)
        {
            fps=files.Length==329?60:48;
            tabby=fps==60 && Breeds[breed]=="Tabby";
            approach=fps==60?Arrival60[breed]:Breeds[breed]=="Siamese"?60:48;
            release=fps==60?Release60[breed]:Release[breed];
            clear=fps==60?Floor60[breed]:FloorWidth[breed];
            first=Read(files[approach],"Ball");
            last=Read(files[release],"Ball");
            if(tabby)withdrawn=Read(files[203],"Ball");
            air=Locate(first,130,250,211,out radiusIn);
            ground=Locate(last,369,452,clear,out radiusOut);
        }

        static PointF Locate(byte[] frame,int y0,int y1,int width,out double radius)
        {
            int left=W,right=0,top=H,bottom=0;
            for(int y=y0;y<y1;y++)for(int x=0;x<width;x++)
            {
                int k=4*(y*W+x);
                if(frame[k+2]<105 || frame[k+2]-frame[k]<60 || frame[k+2]-frame[k+1]<54)continue;
                left=Math.Min(x,left);right=Math.Max(x,right);
                top=Math.Min(y,top);bottom=Math.Max(y,bottom);
            }
            radius=(right-left+bottom-top+2)*.25;
            if(radius<18 || radius>39)throw new InvalidDataException("Check ball separation: "+radius);
            return new PointF((left+right)*.5f,(top+bottom)*.5f);
        }

        public byte[] Correct(byte[] frame,int index)
        {
            if(index>=approach && index<=release)return frame;
            bool arriving=index<approach;
            var sample=arriving?first:last;
            var p=arriving?air:ground;
            double radius=arriving?radiusIn:radiusOut;
            double x,y,angle;
            if(arriving)
            {
                for(int row=0;row<266;row++)Array.Clear(frame,4*row*W,4*211);
                double time=(index-approach)/(double)fps;
                x=p.X+time*212;
                y=p.Y+time*58+time*time*68;
                angle=time*2.6;
            }
            else
            {
                for(int row=330;row<H;row++)Array.Clear(frame,4*row*W,4*clear);
                // The model briefly drew the released yarn again under
                // the withdrawing paw. Only remove that detached patch.
                if(tabby && index>=197 && index<=225)
                    for(int j=365;j<H;j++)
                    {
                        // Preserve the chest and paw connected from the right.
                        var outline=index<201?withdrawn:frame;
                        int end=203;
                        while(end>clear && outline[4*(j*W+end)+3]>8)end--;
                        Array.Clear(frame,4*(j*W+clear),4*(end-clear));
                    }
                double time=(index-release)/(double)fps;
                x=p.X-376*time+74*time*time;
                y=p.Y;
                angle=(x-p.X)/radius;
            }
            if(x+radius+3<=0)return frame;
            double c=Math.Cos(angle),s=Math.Sin(angle);
            int r=(int)Math.Ceiling(radius+3);
            for(int j=Math.Max(0,(int)y-r);j<Math.Min(H,(int)y+r+1);j++)
                for(int i=Math.Max(0,(int)x-r);i<Math.Min(W,(int)x+r+1);i++)
                {
                    double dx=i-x,dy=j-y;
                    if(dx*dx+dy*dy>r*r)continue;
                    Sample(sample,p.X+c*dx+s*dy,p.Y-s*dx+c*dy,frame,4*(j*W+i));
                }
            return frame;
        }
    }

    static void WriteFrame(BinaryWriter writer, byte[] data)
    {
        int x0=W,y0=H,x1=0,y1=0;
        for(int y=0;y<H;y++)for(int x=0;x<W;x++){
            if(data[(y*W+x)*4+3]<12)continue;
            if(x<x0)x0=x;if(x>x1)x1=x;if(y<y0)y0=y;if(y>y1)y1=y;
        }
        if(x0>x1 || y0>y1)throw new InvalidDataException("Empty exposure");
        // Crop on an 8 DIP grid. Even at 125%, moving the crop boundary
        // cannot change the pixel phase of the subject.
        x0=Math.Max(0,(x0-2)/12*12); y0=Math.Max(0,(y0-2)/12*12);
        int w=Math.Min(W,(x1+14)/12*12)-x0,h=Math.Min(H,(y1+14)/12*12)-y0;
        var rgb=new byte[w*h*3];
        var alpha=new byte[w*h];
        for(int y=0;y<h;y++)for(int x=0;x<w;x++)
        {
            int i=y*w+x,k=4*((y0+y)*W+x0+x);
            int opacity=data[k+3];
            if(opacity<10)continue;
            alpha[i]=(byte)opacity;
            for(int c=0;c<3;c++)
                rgb[3*i+c]=(byte)Limit((data[k+c]*255+opacity/2)/opacity);
        }
        // Bleed foreground colour into the invisible padding, preventing
        // JPEG chroma subsampling from drawing a black fringe on light fur.
        for(int y=1;y<h-1;y++)for(int x=1;x<w-1;x++){
            int i=y*w+x;
            if(alpha[i]!=0)continue;
            int p=alpha[i-1]>0?i-1:alpha[i+1]>0?i+1:alpha[i-w]>0?i-w:alpha[i+w]>0?i+w:-1;
            if(p>=0)Buffer.BlockCopy(rgb,3*p,rgb,3*i,3);
        }
        foreach(int n in new[]{x0,y0,w,h})writer.Write((ushort)n);
        using(var image=new Bitmap(w,h,PixelFormat.Format24bppRgb))
        using(var param=new EncoderParameters(1))
        using(var buffer=new MemoryStream())
        {
            var bits=image.LockBits(new Rectangle(0,0,w,h),ImageLockMode.WriteOnly,PixelFormat.Format24bppRgb);
            Marshal.Copy(rgb,0,bits.Scan0,rgb.Length);
            image.UnlockBits(bits);
            param.Param[0]=new EncoderParameter(System.Drawing.Imaging.Encoder.Quality,94L);
            image.Save(buffer,Jpeg,param);
            writer.Write((int)buffer.Length);
            writer.Write(buffer.GetBuffer(),0,(int)buffer.Length);
            buffer.SetLength(0);
            using(var zip=new DeflateStream(buffer,CompressionMode.Compress,true))
                zip.Write(alpha,0,alpha.Length);
            writer.Write((int)buffer.Length);
            writer.Write(buffer.GetBuffer(),0,(int)buffer.Length);
        }
    }

    static string Folder(string shots,string breed,string action)
    {
        if(action=="Blink")return Path.Combine(shots,breed=="Calico"?"blink":breed+"-Blink");
        if(action=="Pet")return Path.Combine(shots,breed+"-Relax");
        if(action=="Nap")return Path.Combine(shots,breed+"-Sleep");
        if(action=="Wash")
        {
            string folder=Path.Combine(shots,breed=="Calico"?"wash":breed+"-Wash");
            return Directory.Exists(folder+"Fix")?folder+"Fix":folder;
        }
        return Path.Combine(shots,"Full",breed+"-"+action);
    }

    // Complete takes contain the approach, contact and release in chronological
    // order. Preserve native 60 Hz pounce frames. Older 48 Hz takes still
    // need a final resample in premultiplied colour.
    static void Forward(string[] files,int breed,string action,bool wideBow,byte[] rest,Action<byte[]> add)
    {
        if(files.Length<96) throw new InvalidDataException("Incomplete take");
        int last=files.Length-1;
        int cursor=0;
        var ball=action=="Ball"?new Yarn(files,breed):null;
        Func<int,byte[]> read=i=>{
            // The interpolator splits the Siamese face for a single tick.
            // Hold the preceding real exposure until the next clean sample.
            int source=ball!=null && files.Length==329 && Breeds[breed]=="Siamese" && i==56 ? 55 : i;
            var frame=Read(files[source],action,wideBow);
            return ball==null?frame:ball.Correct(frame,i);
        };
        var a=read(0);
        var b=read(1);
        int intro=action=="Knock" || action=="Eat"?14:8;
        for(int i=1;i<intro;i++)add(Join(rest,a,(double)i/intro));
        int step=ball!=null && files.Length==329 ? 5 : 4;
        for(int tick=0;tick*step<last*5;tick++)
        {
            int index=tick*step/5;
            if(index>cursor)
            {
                cursor=index;
                a=b;
                b=read(cursor+1);
            }
            int sub=tick*step%5;
            add(sub==0?a:Join(a,b,sub*.2,false));
        }
        add(b);
        for(int i=1;i<=16;i++)add(Join(b,rest,i/17.0));
    }

    static void Pack(string shots,string output,int breedIndex,string action)
    {
        string breed=Breeds[breedIndex], folder=Folder(shots,breed,action);
        string root=Directory.CreateDirectory(Path.Combine(output,breed)).FullName;
        var rest=Seated(breed,Path.Combine(root,"Rest.png"));
        var files=Directory.GetFiles(folder,"????.png").OrderBy(s=>s).ToArray();
        for(int i=0;i<files.Length;i++)
            if(Path.GetFileName(files[i])!=i.ToString("D4")+".png")throw new InvalidDataException(files[i]);
        var timeline=new List<ushort>{0};
        string path=Path.Combine(root,action+".motion");
        using(var file=File.Create(path))
        using(var writer=new BinaryWriter(file))
        {
            writer.Write(0x31435444); // DTC1
            writer.Write(0);writer.Write(0);
            int written=0;
            var filter=new MotionFilter(action,ReferenceFrame(Path.Combine(root,"Rest.png")),
                frame=>WriteFrame(writer,frame));
            Action<byte[]> add=frame=>{
                filter.Add(frame);
                timeline.Add((ushort)++written);
            };
            if(action=="Blink" || action=="Pet" || action=="Nap" || action=="Wash")
            {
                int last=action=="Blink"?55:action=="Pet"?131:action=="Wash"?158:files.Length-1;
                for(int i=0;i<last;i++)
                {
                    var frame=Read(files[i],action);
                    add(i<12?Join(rest,frame,(i+1)/13.0):frame);
                }
                int back=144;
                var end=Read(files[last],action);
                if(action=="Nap")add(end);
                else
                {
                    var before=Read(files[last-1],action);
                    for(int i=1;i<4;i++)add(Join(before,end,i/4.0));
                    add(end);
                    back=timeline.Count-2;
                }
                // Repeat only the curl in reverse after two full breaths.
                for(int i=back;i>0;i--)timeline.Add(timeline[i]);
            }
            else if(action=="Wand")PackWand(files,breed,rest,add);
            else Forward(files,breedIndex,action,action=="Stretch" && breed!="Ragdoll",rest,add);
            filter.Finish();
            timeline.Add(0);
            foreach(ushort id in timeline)writer.Write(id);
            file.Position=4;
            writer.Write(written);writer.Write(timeline.Count);
            Console.WriteLine("{0}/{1} {2} frames, {3} bytes",breed,action,timeline.Count,file.Length);
        }
    }

    static void Main(string[] args)
    {
        if(args.Length>0 && (args[0]=="--remaster-ball" || args[0]=="--remaster-actions"))
        {
            if(args.Length<3 || args.Length>4) throw new ArgumentException("PackMotion "+args[0]+" <old> <new> [breed]");
            Remaster(args[1],args[2],args.Length>3?args[3]:null,args[0]=="--remaster-ball");
            return;
        }
        if(args.Length<2)throw new ArgumentException("PackMotion <shots> <output> [breed] [action]");
        Parallel.For(0,Breeds.Length,new ParallelOptions{MaxDegreeOfParallelism=3},i=>{
            if(args.Length>2 && args[2]!="*" && args[2]!=Breeds[i])return;
            foreach(var action in Actions)
                if(args.Length<4||args[3]==action)Pack(args[0],args[1],i,action);
        });
    }
}
