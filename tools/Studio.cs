using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

// Offline 2D photography stage. Keep the originals intact and pivot cropped
// layers at the neck, shoulder or wrist. All coordinates below are desktop DIPs.
partial class CatFilms
{
    static double Wave(double t) { return Math.Sin(t*2*Math.PI); }
    static double Clamp(double v) { return Math.Max(0,Math.Min(1,v)); }
    static double Ease(double t,double a,double b)
    {
        double s=Clamp((t-a)/(b-a));
        return s*s*(3-2*s);
    }
    static Graphics Canvas(Bitmap surface)
    {
        var g=Graphics.FromImage(surface);
        g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode=System.Drawing.Drawing2D.PixelOffsetMode.Half;
        return g;
    }

    static Bitmap Layer(Bitmap photo, Func<double,double,double> mask)
    {
        var part=photo.Clone(new Rectangle(0,0,photo.Width,photo.Height),PixelFormat.Format32bppArgb);
        var bits=part.LockBits(new Rectangle(0,0,part.Width,part.Height),ImageLockMode.ReadWrite,PixelFormat.Format32bppArgb);
        var data=new byte[bits.Stride*part.Height];
        Marshal.Copy(bits.Scan0,data,0,data.Length);
        for(int y=0;y<part.Height;y++)
            for(int x=0;x<part.Width;x++)
            {
                int a=y*bits.Stride+x*4+3;
                if(data[a]!=0) data[a]=(byte)(data[a]*Clamp(mask(x/2.0,y/2.0)));
            }
        Marshal.Copy(data,0,bits.Scan0,data.Length);
        part.UnlockBits(bits);
        return part;
    }


    static void Paint(Graphics g, Bitmap b, double x=0,double y=0,double angle=0,double pivotX=0,double pivotY=0)
    {
        var state=g.Save();
        g.TranslateTransform((float)(pivotX+x),(float)(pivotY+y));
        g.RotateTransform((float)angle);
        g.DrawImage(b,(float)-pivotX,(float)-pivotY,142,126);
        g.Restore(state);
    }

    // Composite in premultiplied colour space. The background stays transparent
    // and the kitten stays opaque when two aligned exposures overlap.
    static void Mix(Bitmap a, Bitmap b, double progress)
    {
        Rectangle rect=new Rectangle(0,0,a.Width,a.Height);
        var aa=a.LockBits(rect,ImageLockMode.ReadWrite,PixelFormat.Format32bppPArgb);
        var bb=b.LockBits(rect,ImageLockMode.ReadOnly,PixelFormat.Format32bppPArgb);
        var from=new byte[aa.Stride*aa.Height];
        var to=new byte[from.Length];
        Marshal.Copy(aa.Scan0,from,0,from.Length);
        Marshal.Copy(bb.Scan0,to,0,to.Length);
        int f=(int)(progress*256);
        for(int i=0;i<from.Length;i++) from[i]=(byte)((from[i]*(256-f)+to[i]*f+128)>>8);
        Marshal.Copy(from,0,aa.Scan0,from.Length);
        a.UnlockBits(aa);
        b.UnlockBits(bb);
    }

    // Individual barbs trail the bell. The impulse comes from the paw at
    // contact, and is damped before the next pass.
    static void Plume(Graphics g, Color tint, double angle, double length, double bend)
    {
        var saved=g.Save();
        g.RotateTransform((float)angle);
        using(var pen=new Pen(tint,.47f))
        {
            for(int i=1;i<72;i++)
            {
                double t=i/72.0;
                float width=(float)((4.3+1.55*Wave(i*.31))*Math.Pow(Math.Sin(Math.PI*t),.73));
                float x=(float)(bend*t*t+.42*Wave(1.2*t)), y=(float)(length*t);
                for(int side=-1;side<=1;side+=2)
                {
                    double lit=.83+.095*side+.17*Wave(i*.381);
                    pen.Color=Color.FromArgb(163,(int)(tint.R*lit),(int)(tint.G*lit),(int)(tint.B*lit));
                    g.DrawBezier(pen,x,y,x+side*2,y+1,x+side*width,y+width,
                        x+side*width+(float)Wave(i*.21),y+width*1.96f);
                }
            }
            pen.Color=Color.FromArgb(135,255,255,250);
            g.DrawBezier(pen,0,0,0,(float)length/3,(float)bend/3,(float)length*2/3,(float)bend,(float)length);
        }
        g.Restore(saved);
    }

    static void Teaser(Graphics g,double x,double y,double swing,double bend)
    {
        float bx=(float)x,by=(float)y,tx=(float)(x-9+swing*.15),ty=by-20;
        using(var wood=new Pen(Color.FromArgb(110,69,42),2.3f))
        using(var glint=new Pen(Color.FromArgb(220,170,113),.95f))
        using(var cord=new Pen(Color.FromArgb(94,68,51),.85f))
        using(var brass=new LinearGradientBrush(new RectangleF(bx-4,by-4,8,8),Color.Khaki,Color.SaddleBrown,70f))
        {
            g.DrawBezier(wood,-6,17,2,13,tx-8,ty-2,tx,ty);
            g.DrawBezier(glint,-6,16.5f,2,12.5f,tx-8,ty-2.5f,tx,ty-.5f);
            g.DrawBezier(cord,tx,ty,tx,ty+11,bx,by-10,bx,by);
            var state=g.Save();
            g.TranslateTransform(bx,by);
            Plume(g,Color.FromArgb(225,93,96),swing-18+bend,24,bend*.88);
            Plume(g,Color.FromArgb(231,212,172),swing-3,30,bend*.6);
            Plume(g,Color.FromArgb(36,177,175),swing+21-bend*.82,31,bend);
            g.Restore(state);
            g.FillEllipse(brass,bx-3.5f,by-3.5f,7,7);
            g.FillEllipse(Brushes.WhiteSmoke,bx-1.9f,by-2,1.5f,1.5f);
            g.FillEllipse(Brushes.SaddleBrown,bx-.8f,by+.4f,1.6f,1.6f);
        }
    }

    // Wind overlapping strands inside a circular silhouette. The threads turn
    // with the ball, while the soft light and contact shadow stay in the scene.
    static void Yarn(Graphics g,double x,double y,double grip)
    {
        var saved=g.Save();
        g.TranslateTransform((float)x,(float)(y+grip));
        g.ScaleTransform((float)(1+.04*grip),(float)(1-.08*grip));
        using(var path=new GraphicsPath())
        {
            path.AddEllipse(-13,-13,26,26);
            g.FillPath(Brushes.IndianRed,path);
            var wind=g.Save();
            g.SetClip(path);
            g.RotateTransform((float)(x*180/Math.PI/13));
            using(var thread=new Pen(Color.Coral,1.8f))
            {
                for(int layer=0;layer<4;layer++)
                {
                    g.RotateTransform(69);
                    int n=layer==0?9:layer==1?5:layer==2?3:2;
                    for(int j=-n;j<=n;j++)
                    {
                        float a=j*2.15f;
                        thread.Color=Color.FromArgb(152,53,31);
                        thread.Width=2.6f;
                        g.DrawBezier(thread,a,-16,a+4,-8,a+5,7,a,16);
                        thread.Width=1.85f;
                        thread.Color=(j==-1 && layer==2) ? Color.Bisque : Color.FromArgb(234,102+7*(j%3),61);
                        g.DrawBezier(thread,a,-16,a+4,-8,a+5,7,a,16);
                        thread.Color=Color.FromArgb(125,255,211,170);
                        thread.Width=.5f;
                        g.DrawBezier(thread,a-.4f,-16,a+3.6f,-8,a+4.6f,7,a-.4f,16);
                    }
                }
            }
            g.Restore(wind);
            using(var light=new PathGradientBrush(path))
            {
                light.CenterPoint=new PointF(-4,-6);
                light.CenterColor=Color.FromArgb(50,255,235,197);
                light.SurroundColors=new[]{Color.FromArgb(147,75,34,20)};
                g.FillPath(light,path);
            }
            using(var fuzz=new Pen(Color.FromArgb(108,255,198,135),.5f))
                for(int i=0;i<105;i++)
                {
                    double a=i*2.4+x/13;
                    float dx=(float)Math.Cos(a),dy=(float)Math.Sin(a);
                    float r=12.3f+(float)Wave(i*.21);
                    g.DrawLine(fuzz,r*dx,r*dy,(r+.8f)*dx-1.3f*dy,(r+.8f)*dy+1.3f*dx);
                }
            if(grip>0)
            {
                g.SetClip(path);
                using(var touch=new GraphicsPath())
                {
                    touch.AddEllipse(-8,-15,26,21);
                    using(var shade=new PathGradientBrush(touch))
                    {
                        shade.CenterColor=Color.FromArgb((int)(172*grip),53,26,19);
                        shade.SurroundColors=new[]{Color.Transparent};
                        g.FillPath(shade,touch);
                    }
                }
            }
        }
        g.Restore(saved);
    }
}
