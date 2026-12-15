using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

// Extend one stable, tucked pose with two breaths. Only the upper thorax
// moves; the feet, head, tail and ground contact are outside the moving area.
class RestingClip
{
    const int Settle = 144, Breath = 150;
    static double Ease(double x) { x=Math.Max(0,Math.Min(1,x)); return x*x*(3-2*x); }

    static void Main(string[] args)
    {
        string breed=args[0],root=args[1],input=Path.Combine(root,breed=="Calico"?"nap":breed+"-Nap");
        string output=Directory.CreateDirectory(Path.Combine(root,breed+"-Sleep")).FullName;
        for(int i=0;i<Settle;i++)
        {
            var file=i.ToString("D4")+".png";
            File.Copy(Path.Combine(input,file),Path.Combine(output,file),true);
        }
        using(var still=new Bitmap(Path.Combine(input,Settle.ToString("D4")+".png")))
        {
            int w=still.Width,h=still.Height;
            var rect=new Rectangle(0,0,w,h);
            const PixelFormat format=PixelFormat.Format32bppPArgb;
            var src=new byte[w*h*4];
            var dst=new byte[src.Length];
            var raw=still.LockBits(rect,ImageLockMode.ReadOnly,format);
            Marshal.Copy(raw.Scan0,src,0,src.Length);
            still.UnlockBits(raw);
            double x0=breed=="Bangs"?.379:breed=="Tuxedo"?.51:breed=="Ragdoll"?.438:.442;
            double span=breed=="Bangs"?.136:.202;
            double y0=breed=="Bangs"?.562:.605;
            var rib=new double[w*h];
            for(int y=0;y<h-1;y++)
                for(int x=0;x<w;x++)
                {
                    double a=(x/(double)w-x0)/span, b=(y/(double)h-y0)/.238;
                    rib[y*w+x]=Ease(1-a*a-b*b);
                }
            using(var frame=new Bitmap(w,h,format))
            {
                for(int f=0;f<=2*Breath;f++)
                {
                    double t=(f%Breath)/(double)Breath;
                    double rise=Ease(t/.39)-Ease((t-.41)/.55);
                    double amount=h*.019*rise*(f>Breath?.92:1);
                    Buffer.BlockCopy(src,0,dst,0,src.Length);
                    for(int i=0;i<rib.Length;i++)
                    {
                        if(rib[i]==0) continue;
                        double dy=amount*rib[i];
                        int v=(int)dy,frac=(int)((dy-v)*256),p=i*4,k=p+v*w*4;
                        if(k+4*w+3>=src.Length) continue;
                        for(int c=0;c<4;c++)
                            dst[p+c]=(byte)((src[k+c]*(256-frac)+src[k+4*w+c]*frac+128)>>8);
                    }
                    var bits=frame.LockBits(rect,ImageLockMode.WriteOnly,format);
                    Marshal.Copy(dst,0,bits.Scan0,dst.Length);
                    frame.UnlockBits(bits);
                    string name=(f+Settle).ToString("D4")+".png";
                    frame.Save(Path.Combine(output,name),ImageFormat.Png);
                }
            }
        }
    }
}
