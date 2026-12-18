using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

partial class PackMotion
{
    // Work from the archived DTC1 exposures when the video masters are absent.
    // Never overwrite an input or feed a remastered JPEG back into the encoder.
    static void Remaster(string input,string output,string breed,bool ball)
    {
        if (breed!=null && !Breeds.Contains(breed)) throw new ArgumentException(breed);
        Parallel.ForEach(Breeds.Where(b=>breed==null || b==breed),
            new ParallelOptions { MaxDegreeOfParallelism=3 }, id=>{
            string source=Path.Combine(input,id);
            string dest=Directory.CreateDirectory(Path.Combine(output,id)).FullName;
            byte[] portrait=ReferenceFrame(Path.Combine(source,"Rest.png"));
            foreach (string action in Actions)
                if ((action=="Ball")==ball)
                    RemasterFile(source,dest,action,portrait);
        });
    }

    static byte[] ReferenceFrame(string path)
    {
        using (var portrait=new Bitmap(path))
        using (var stage=new Bitmap(W,H,Format))
        {
            // 192 dpi portrait on the same 144 dpi stage as the takes.
            Paint(portrait,stage,0,216,264,216,192);
            return Pixels(stage);
        }
    }

    static void RemasterFile(string source,string dest,string action,byte[] portrait)
    {
        string src=Path.Combine(source,action+".motion");
        string dst=Path.Combine(dest,action+".motion");
        using (var reader=new BinaryReader(File.OpenRead(src)))
        {
            int magic=reader.ReadInt32(), count=reader.ReadInt32(), ticks=reader.ReadInt32();
            if (magic!=0x31435444 || count<5 || count>4096 || ticks<count+2 || ticks>8192)
                throw new InvalidDataException(src);
            reader.BaseStream.Seek(-2*ticks,SeekOrigin.End);
            var timeline=new ushort[ticks];
            for (int i=0;i<ticks;i++) timeline[i]=reader.ReadUInt16();
            var order=timeline.Skip(1).Take(count).ToArray();
            if (timeline[0]!=0 || timeline[ticks-1]!=0 || timeline.Any(v=>v>count) ||
                order.Contains((ushort)0) || order.Distinct().Count()!=count)
                throw new InvalidDataException(src);

            // Some turnaround frames were appended out of order. Process
            // them in playback order, then restore their original record IDs.
            reader.BaseStream.Position=12;
            var encoded=new byte[count+1][];
            int written=0;
            var filter=new MotionFilter(action,portrait,frame=>{
                using (var buffer=new MemoryStream())
                using (var writer=new BinaryWriter(buffer))
                {
                    WriteFrame(writer,frame);
                    encoded[order[written++]]=buffer.ToArray();
                }
            });
            var pending=new Dictionary<int,byte[]>();
            int next=0;
            for (int i=1;i<=count;i++)
            {
                pending.Add(i,Unpack(reader));
                byte[] pixels;
                while (next<count && pending.TryGetValue(order[next],out pixels))
                {
                    pending.Remove(order[next++]);
                    filter.Add(pixels);
                }
            }
            filter.Finish();
            if (written!=count || reader.BaseStream.Position!=reader.BaseStream.Length-2*ticks)
                throw new InvalidDataException(src);
            using (var writer=new BinaryWriter(new FileStream(dst,FileMode.CreateNew,FileAccess.Write)))
            {
                writer.Write(magic); writer.Write(count); writer.Write(ticks);
                for (int i=1;i<=count;i++) writer.Write(encoded[i]);
                foreach (ushort record in timeline) writer.Write(record);
                Console.WriteLine("{0}/{1} {2} frames, {3} bytes",Path.GetFileName(source),action,ticks,writer.BaseStream.Length);
            }
        }
    }

    static byte[] Unpack(BinaryReader reader)
    {
        int x=reader.ReadUInt16(), y=reader.ReadUInt16(), w=reader.ReadUInt16(), h=reader.ReadUInt16();
        if (w==0 || h==0 || x+w>W || y+h>H) throw new InvalidDataException();
        var rgb=new byte[w*h*4];
        using (var stream=new MemoryStream(reader.ReadBytes(reader.ReadInt32())))
        using (var image=new Bitmap(stream))
        {
            if (image.Width!=w || image.Height!=h) throw new InvalidDataException();
            var bits=image.LockBits(new Rectangle(0,0,w,h),ImageLockMode.ReadOnly,PixelFormat.Format32bppRgb);
            try { Marshal.Copy(bits.Scan0,rgb,0,rgb.Length); }
            finally { image.UnlockBits(bits); }
        }
        var alpha=new byte[w*h];
        using (var stream=new MemoryStream(reader.ReadBytes(reader.ReadInt32())))
        using (var zip=new DeflateStream(stream,CompressionMode.Decompress))
            for (int i=0;i<alpha.Length;)
            {
                int n=zip.Read(alpha,i,alpha.Length-i);
                if (n==0) throw new EndOfStreamException();
                i+=n;
            }
        var data=new byte[W*H*4];
        for (int j=0;j<h;j++) for (int i=0;i<w;i++)
        {
            int k=j*w+i, dst=4*((y+j)*W+x+i), a=alpha[k];
            if (a==0) continue;
            data[dst+3]=(byte)a;
            for (int ch=0;ch<3;ch++)
                data[dst+ch]=(byte)((rgb[k*4+ch]*a+127)/255);
        }
        return data;
    }

    // Input and output are full-stage premultiplied BGRA. The same pass
    // accepts fresh transparent takes and the archived, already keyed DTC1s.
    sealed class MotionFilter
    {
        const int Radius = 10;
        readonly Action<byte[]> write;
        readonly string action;
        readonly Shot reference;
        readonly double restDetail;
        readonly List<Shot> shots = new List<Shot>();
        int next, emitted;
        byte[] before, current;

        sealed class Shot
        {
            public byte[] Pixels;
            public double Light, Edge, Detail;
            public int Left = W, Right, Top = H, Bottom;

            public Shot(byte[] pixels,bool wand=false)
            {
                Pixels = pixels;
                long area = 0, light = 0, gradient = 0, coverage = 0;
                for (int i=0; i<pixels.Length; i+=4)
                {
                    int a=pixels[i+3];
                    bool coat=!wand || i/4%W>=235;
                    if (coat && i>=4*W)
                    {
                        int dx=a-pixels[i-1],dy=a-pixels[i-4*W+3];
                        gradient+=dx*dx+dy*dy;
                    }
                    if (a==0) continue;
                    int x=i/4%W, y=i/4/W;
                    Left=Math.Min(Left,x); Right=Math.Max(Right,x);
                    Top=Math.Min(Top,y); Bottom=Math.Max(Bottom,y);
                    if (!coat) continue;
                    coverage+=a;
                    int b=pixels[i], g=pixels[i+1], r=pixels[i+2];
                    // The travelling yarn should not change the coat's light.
                    if (r-g>60 && r-b>60) continue;
                    area+=a;
                    light+=r+2*g+b;
                }
                Light=255.0*light/(4*Math.Max(1,area));
                Edge=Math.Sqrt(gradient/(double)Math.Max(1,coverage));
            }
        }

        public MotionFilter(string action,byte[] portrait,Action<byte[]> write)
        {
            this.action=action;
            this.write=write;
            reference=new Shot(portrait);
            restDetail=CoatDetail(portrait,reference);
        }

        public void Add(byte[] pixels)
        {
            var shot=new Shot(pixels,action=="Wand");
            if (action=="Ball") shot.Detail=CoatDetail(pixels,shot);
            shots.Add(shot);
            if (shots.Count>next+Radius) Emit();
        }

        public void Finish()
        {
            while (next<shots.Count) Emit();
            if (current!=null) write(current);
        }

        void Emit()
        {
            // A reversible take turns around at its last unique pose.
            bool reverse=action=="Blink" || action=="Pet" || action=="Wash" || action=="Nap";
            int last=shots.Count-1;
            int distance=reverse ? next : Math.Min(next,last-next);
            var left=shots[Math.Max(0,next-2)];
            var prev=shots[Math.Max(0,next-1)];
            var center=shots[next];
            var after=shots[Math.Min(last,next+1)];
            var right=shots[Math.Min(last,next+2)];
            double local=(left.Light+prev.Light+center.Light+after.Light+right.Light)/5;
            int limit=action=="Ball"?12:5;
            double tone=Math.Max(-limit,Math.Min(limit,shots.Average(f=>f.Light)-local));
            var result=Develop(left,prev,center,after,right,tone);
            // Keep the exact idle portrait during the lead-in while the
            // generated plate settles and the yarn is still offstage.
            if (action=="Ball" && emitted<26)
                result=Join(reference.Pixels,result,Math.Max(0,(emitted-16)/10.0));
            else if (distance<5) result=Join(reference.Pixels,result,(distance+1)/6.0);
            emitted++;
            // Reject short reversals caused by occlusion. On the native
            // pounce also limit acceleration between 24 Hz exposures.
            if (current!=null)
            {
                var clean=(byte[])current.Clone();
                if (before!=null)
                    for (int i=0;i<clean.Length;i++)
                    {
                        int a=before[i], b=current[i], c=result[i];
                        if (a==b || b==c) continue;
                        if (action=="Wand" && (i/4)%W<235) continue;
                        int median=Math.Max(Math.Min(a,c),Math.Min(b,Math.Max(a,c)));
                        if (action=="Ball")
                        {
                            int drift=(a+c-2*b)/4;
                            int correction=median==b ? Math.Max(-20,Math.Min(20,drift)) :
                                (2*(median-b)+3*drift)/5;
                            clean[i]=(byte)Math.Max(0,Math.Min(255,b+Math.Max(-100,Math.Min(100,correction))));
                        }
                        else clean[i]=(byte)(b+Math.Max(-56,Math.Min(56,2*(median-b)/3)));
                    }
                write(clean);
            }
            before=current;
            current=result;
            if (++next>Radius) { shots.RemoveAt(0); next--; }
        }

        // Match both sides of each patch to its current pose. The alpha
        // term tracks black tails even on a transparent background.
        const int Step=10;
        static Point Velocity(byte[] prev, byte[] frame, byte[] after, int x, int y)
        {
            x=Math.Max(14,Math.Min(W-15,x));
            y=Math.Max(14,Math.Min(H-15,y));
            int best=int.MaxValue, vx=0, vy=0;
            for (int step=4; step>0; step/=2)
            {
                int cx=vx, cy=vy;
                for (int dy=cy-step;dy<=cy+step;dy+=step)
                    for (int dx=cx-step;dx<=cx+step;dx+=step)
                    {
                        int shift=4*(dy*W+dx), cost=6*(dx*dx+dy*dy);
                        for (int j=y-6; j<=y+6 && cost<best; j+=3)
                            for (int i=x-6; i<=x+6; i+=3)
                            {
                                int p=4*(j*W+i);
                                cost+=Math.Abs(frame[p+1]-prev[p-shift+1])+Math.Abs(frame[p+1]-after[p+shift+1]);
                                cost+=Math.Abs(frame[p+3]-prev[p-shift+3])+Math.Abs(frame[p+3]-after[p+shift+3]);
                            }
                        if (cost<best) { best=cost; vx=dx; vy=dy; }
                    }
                if (best<90) break;
            }
            return new Point(vx,vy);
        }

        static double Interpolate(int a,int b,int c,int d,double u,double v)
        {
            return ((1-u)*a+u*b)*(1-v)+((1-u)*c+u*d)*v;
        }

        byte[] Develop(Shot a,Shot b,Shot c,Shot d,Shot e,double tone)
        {
            int cols=(c.Right-c.Left)/Step+2, rows=(c.Bottom-c.Top)/Step+2;
            var motion=new Point[cols*rows];
            for (int j=0;j<rows;j++)
                for (int i=0;i<cols;i++)
                    motion[j*cols+i]=Velocity(b.Pixels,c.Pixels,d.Pixels,c.Left+i*Step,c.Top+j*Step);
            var result=new byte[W*H*4];
            var neighbours=new byte[16];
            for (int y=c.Top;y<=c.Bottom;y++)
                for (int x=c.Left;x<=c.Right;x++)
                {
                    int p=4*(y*W+x), alpha=c.Pixels[p+3];
                    if (alpha==0 && (b.Pixels[p+3]==0 || d.Pixels[p+3]==0)) continue;
                    int k=(y-c.Top)/Step*cols+(x-c.Left)/Step;
                    var ul=motion[k]; var ur=motion[k+1]; var ll=motion[k+cols]; var lr=motion[k+cols+1];
                    double u=(x-c.Left)%Step/(double)Step, v=(y-c.Top)%Step/(double)Step;
                    double dx=.8*Interpolate(ul.X,ur.X,ll.X,lr.X,u,v);
                    double dy=.8*Interpolate(ul.Y,ur.Y,ll.Y,lr.Y,u,v);
                    Sample(a.Pixels,x-2*dx,y-2*dy,neighbours,0);
                    Sample(b.Pixels,x-dx,y-dy,neighbours,4);
                    Sample(d.Pixels,x+dx,y+dy,neighbours,8);
                    Sample(e.Pixels,x+2*dx,y+2*dy,neighbours,12);
                    int coverage=alpha+neighbours[3]+neighbours[7]+neighbours[11]+neighbours[15];
                    if (coverage==0) continue;
                    int opacity=Math.Max(alpha-72,Math.Min(alpha+72,(coverage+2)/5));
                    result[p+3]=(byte)opacity;
                    for (int ch=0;ch<3;ch++)
                    {
                        int value=c.Pixels[p+ch];
                        int sum=value+neighbours[ch]+neighbours[ch+4]+neighbours[ch+8]+neighbours[ch+12];
                        double colour=255.0*sum/coverage;
                        if (alpha>0)
                        {
                            double here=255.0*value/alpha;
                            colour=Math.Max(here-42,Math.Min(here+42,colour));
                        }
                        result[p+ch]=(byte)(Math.Max(0,Math.Min(255,colour+tone))*opacity/255+.5);
                    }
                }
            // Every fifth output from 24 or 48 Hz coincides with a source
            // exposure, which can have a much steeper silhouette.
            // Only soften peaks relative to a full five-tick sampling cycle.
            double mean=(a.Edge+b.Edge+c.Edge+d.Edge+e.Edge)/5;
            double excess=c.Edge/Math.Max(.01,mean)-1;
            int extra=action=="Ball" ? (int)Math.Round(256*Math.Max(0,Math.Min(1,7.5*excess))) : 0;
            return MatchPortrait(result,c,extra,(a.Detail+b.Detail+c.Detail+d.Detail+e.Detail)/5);
        }

        static int Luma(byte[] data,int p)
        {
            return (54*data[p+2]+183*data[p+1]+19*data[p]+128)>>8;
        }

        // Compare luma differences inside opaque fur at the same dpi. Leave
        // out the wand and bowl. During a jump, sample the entire stage
        // and exclude red yarn instead: the cat also crosses to the left.
        double CoatDetail(byte[] data,Shot bounds)
        {
            long sum=0, count=0;
            bool ball=action=="Ball";
            for (int y=Math.Max(ball?3:185,bounds.Top);y<=bounds.Bottom;y++)
                for (int x=Math.Max(ball?3:235,bounds.Left);x<=bounds.Right;x++)
                {
                    int p=4*(y*W+x);
                    if (data[p+3]<245 || data[p-1]<245 || data[p-4*W+3]<245 ||
                        data[p-9]<245 || data[p-12*W+3]<245) continue;
                    if (ball && data[p+2]-data[p+1]>60 && data[p+2]-data[p]>60) continue;
                    int value=Luma(data,p);
                    int dx=value-Luma(data,p-4), dy=value-Luma(data,p-4*W);
                    sum+=dx*dx+dy*dy;
                    count++;
                }
            return Math.Sqrt(sum/(double)Math.Max(1,count));
        }

        static double Amount(double original,double soft,double target)
        {
            return Math.Max(0,Math.Min(1,(original-target)/Math.Max(.01,original-soft)));
        }

        byte[] MatchPortrait(byte[] aligned,Shot c,int extra,double localDetail)
        {
            bool ball=action=="Ball";
            var frame=Join(c.Pixels,aligned,ball ? .72 : .36,false);
            var soft=Soften(frame,c,extra);
            // Undo the archived two-pixel boost before sacrificing finer
            // one-pixel fur detail. Only use opaque taps for this estimate.
            for (int y=Math.Max(2,c.Top);y<=Math.Min(H-3,c.Bottom);y++)
                for (int x=Math.Max(2,c.Left);x<=Math.Min(W-3,c.Right);x++)
                {
                    int p=4*(y*W+x);
                    if ((soft[p+3]&frame[p-5]&frame[p+11]&frame[p-8*W+3]&frame[p+8*W+3])!=255) continue;
                    for (int i=p;i<p+3;i++)
                    {
                        int value=frame[i];
                        int sum=frame[i-8]+frame[i+8]+frame[i-8*W]+frame[i+8*W];
                        int relaxed=value+Math.Max(-20,Math.Min(20,(sum-4*value)/9));
                        soft[i]=(byte)((3*relaxed+soft[i]+2)/4);
                    }
                }
            // Do not increase edge contrast, even on a soft landing.
            // Suppress only unusually sharp frames within a motion cycle.
            double target=(ball ? .94 : .955)*restDetail;
            double measured=CoatDetail(frame,c);
            double softDetail=CoatDetail(soft,c);
            if (ball && softDetail>target)
            {
                // Some seated frames in the recovery still exceed the
                // portrait after the first pass. Limit just that excess.
                var relaxed=Soften(soft,c,0);
                double blend=Amount(softDetail,CoatDetail(relaxed,c),target);
                soft=Join(soft,relaxed,blend,false);
                softDetail=CoatDetail(soft,c);
            }
            double detail=Amount(measured,softDetail,target);
            if (ball)
            {
                double peak=c.Detail/Math.Max(1,localDetail)-1;
                detail=Math.Max(detail, Math.Min(.85, 1.5*peak));
            }
            double edge=Amount(c.Edge,c.Edge*.76,(ball ? .92 : .98)*reference.Edge);
            if (ball) edge=Math.Min(1,edge+extra/398.0);
            for (int y=c.Top;y<=c.Bottom;y++)
                for (int x=c.Left;x<=c.Right;x++)
                {
                    int p=4*(y*W+x);
                    if (action=="Wand" && x<235)
                    {
                        // Keep the independently drawn cord and tassel.
                        Buffer.BlockCopy(c.Pixels,p,frame,p,4);
                        continue;
                    }
                    if (frame[p+3]==0) continue;
                    double amount=soft[p+3]==255 && frame[p+3]==255 ? detail : edge;
                    int weight=(int)Math.Round(256*amount);
                    for (int i=p;i<p+4;i++)
                        frame[i]=(byte)((frame[i]*(256-weight)+soft[i]*weight+128)>>8);
                }
            return frame;
        }

        // A small symmetric low pass also treats the matte. Filtering colour
        // and coverage together avoids bright outlines on dark desktops.
        static byte[] Soften(byte[] data,Shot bounds,int extra)
        {
            var output=(byte[])data.Clone();
            for (int y=Math.Max(1,bounds.Top-1);y<=Math.Min(H-2,bounds.Bottom+1);y++)
                for (int x=Math.Max(1,bounds.Left-1);x<=Math.Min(W-2,bounds.Right+1);x++)
                {
                    int p=4*(y*W+x), stride=4*W;
                    int mix=(data[p+3]&data[p-1]&data[p+7]&data[p-stride+3]&data[p+stride+3])==255 ? 0 : extra;
                    for (int i=p;i<p+4;i++)
                    {
                        int sides=data[i-4]+data[i+4]+data[i-stride]+data[i+stride];
                        int corners=data[i-stride-4]+data[i-stride+4]+data[i+stride-4]+data[i+stride+4];
                        int mild=(16*data[i]+4*sides+corners+18)/36;
                        int soft=(data[i]+sides+corners+4)/9;
                        output[i]=(byte)((mild*(256-mix)+soft*mix+128)>>8);
                    }
                }
            return output;
        }
    }
}
