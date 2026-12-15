using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

// Two-dimensional pose rig. Bones have independent pivots and smooth
// attachment weights. The feet, dish and static fur have zero influence.
partial class CatFilms
{
    const int Width=284, Height=252;
    const PixelFormat Format=PixelFormat.Format32bppPArgb;
    static readonly Rectangle Bounds=new Rectangle(0,0,Width,Height);
    readonly Dictionary<string,byte[]> plates=new Dictionary<string,byte[]>();
    readonly byte[] canvas=new byte[Width*Height*4];
    readonly double[] sourceX=new double[(Width/4+1)*(Height/4+1)];
    readonly double[] sourceY=new double[(Width/4+1)*(Height/4+1)];

    static byte[] ReadPlate(Bitmap b)
    {
        var bytes=new byte[Width*Height*4];
        var bits=b.LockBits(Bounds,ImageLockMode.ReadOnly,Format);
        Marshal.Copy(bits.Scan0,bytes,0,bytes.Length);
        b.UnlockBits(bits);
        return bytes;
    }
    static void WritePlate(Bitmap b,byte[] data)
    {
        var bits=b.LockBits(Bounds,ImageLockMode.WriteOnly,Format);
        Marshal.Copy(data,0,bits.Scan0,data.Length);
        b.UnlockBits(bits);
    }

    struct Joint
    {
        readonly double x,y,dx,dy,c,s;
        readonly Func<double,double,double> influence;
        public Joint(double x,double y,double angle,double dx,double dy,Func<double,double,double> influence)
        {
            this.x=x; this.y=y; this.dx=dx; this.dy=dy;
            this.influence=influence;
            c=Math.Cos(angle*Math.PI/180); s=Math.Sin(angle*Math.PI/180);
        }

        public void Locate(ref double u,ref double v)
        {
            double weight=influence(u,v);
            if(weight<=0) return;
            double a=u-x-dx,b=v-y-dy;
            u+=weight*((c-1)*a+s*b-dx);
            v+=weight*((c-1)*b-s*a-dy);
        }
    }
    static double Around(double x,double y,double cx,double cy,double rx,double ry)
    {
        x=(x-cx)/rx; y=(y-cy)/ry;
        return Ease(x*x+y*y,1,.29);
    }

    // Inverse bone coordinates on a two-DIP grid. The shared lattice keeps
    // joints closed. Bilinear texture sampling preserves fine fur at subpixels.
    void Pose(Graphics g,string name,params Joint[] joints)
    {
        byte[] src=plates[name];
        const int stride=Width/4+1;
        for(int y=0;y<=Height/4;y++)
            for(int x=0;x<=Width/4;x++)
            {
                double u=x*2,v=y*2;
                foreach(var joint in joints) joint.Locate(ref u,ref v);
                sourceX[y*stride+x]=2*u;
                sourceY[y*stride+x]=2*v;
            }
        Array.Clear(canvas,0,canvas.Length);
        for(int y=0;y<Height;y++)
        {
            int row=(y/4)*stride;
            double ty=(y%4)*.25;
            for(int x=0;x<Width;x+=4)
            {
                int k=row+x/4;
                double u=sourceX[k]*(1-ty)+sourceX[k+stride]*ty;
                double v=sourceY[k]*(1-ty)+sourceY[k+stride]*ty;
                double du=(sourceX[k+1]*(1-ty)+sourceX[k+1+stride]*ty-u)*.25;
                double dv=(sourceY[k+1]*(1-ty)+sourceY[k+1+stride]*ty-v)*.25;
                for(int j=0;j<4;j++,u+=du,v+=dv)
                {
                    if(u<0 || v<0 || u>=Width-1 || v>=Height-1) continue;
                    int p=((int)v*Width+(int)u)*4;
                    int outPos=(y*Width+x+j)*4;
                    int fx=(int)((u-(int)u)*256), fy=(int)((v-(int)v)*256);
                    int next=p+Width*4;
                    if((src[p+3]|src[p+7]|src[next+3]|src[next+7])==0) continue;
                    for(int ch=0;ch<4;ch++)
                    {
                        int a=src[p+ch]*(256-fx)+src[p+4+ch]*fx;
                        int b=src[next+ch]*(256-fx)+src[next+4+ch]*fx;
                        canvas[outPos+ch]=(byte)((a*(256-fy)+b*fy+32768)>>16);
                    }
                }
            }
        }
        using(var ink=new Bitmap(Width,Height,Format))
        {
            WritePlate(ink,canvas);
            g.DrawImage(ink,0,0,142,126);
        }
    }

    static readonly int[] noseX={59,56,63,54,64,59,59,56,59};
    static readonly int[] eyeY={35,35,34,34,34,35,35,34,36};
    static readonly int[] pawX={53,54,53,53,45,45,45,45,51};

    void Swat(Graphics g,double angle,double reach,double beat)
    {
        Pose(g,"Swat",
            new Joint(70,92,-2.8*reach,0,0,(x,y)=>Ease(y,116,55)),
            new Joint(68,53,2.1*Wave(beat-.19),0,-.5*reach,(x,y)=>Ease(y,60,34)*Ease(x,36,51)),
            new Joint(36,61,angle,0,0,(x,y)=>Ease(x,40,24)*Ease(y,88,70)*Ease(y,24,43)));
    }

    void KnockPose(Graphics g,double cx,double lift,double ring,double down)
    {
        if(!plates.ContainsKey("Knocking"))
        {
            // Remove only the ceramic rim of the contact exposure. The whole
            // foreleg, all the way to the shoulder, stays connected.
            byte[] tap=(byte[])plates["Tap"].Clone();
            for(int y=168;y<Height;y++)
                for(int x=0;x<Width;x++)
                {
                    double a=x*.5-cx, b=y*.5;
                    if(a>16) continue;
                    int p=(y*Width+x)*4;
                    bool ceramic=tap[p+1]>tap[p+2]+4 && tap[p]>tap[p+2]+3;
                    if(b>91 && (ceramic||b+.056*a*a>(id==8?102:105)))
                        for(int c=0;c<4;c++) tap[p+c]=0;
                }
            plates["Knocking"]=tap;
        }
        var baseState=g.Save();
        g.SetClip(new RectangleF(0,86,(float)(cx+17),39));
        Paint(g,parts["Lift"],1.1*ring);
        g.Restore(baseState);
        Pose(g,"Knocking",
            new Joint(68,62,-2.4*down,0,1.6*down,(x,y)=>Ease(y,69,39)),
            new Joint(cx,64,8*lift,-1.8*lift,-11*lift,
                (x,y)=>Ease(y,55,88)*Ease(Math.Abs(x-cx+3*lift),18,10)));
    }

    // Only the lids change. There is no new silhouette and no motion at
    // the ears, cheeks or paws, even when the two photographic cells differ.
    void Eyes(Graphics g,double shut,double tip)
    {
        var open=plates["Sit"];
        var closed=plates["Blink"];
        var result=plates["Expression"];
        Array.Copy(open,result,open.Length);
        for(int y=32;y<110;y++)
            for(int x=78;x<211;x++)
            {
                double vertical=y*.5-eyeY[id];
                double horizontal=Math.Abs(x*.5-71);
                double area=Ease(horizontal,26,17)*Ease(Math.Abs(vertical),16,10);
                double lid=Ease(vertical,shut*28-8,shut*28-17);
                int mix=(int)(256*area*shut*lid);
                int i=(y*Width+x)*4;
                for(int ch=0;ch<3;ch++)
                    result[i+ch]=(byte)((open[i+ch]*(256-mix)+closed[i+ch]*mix)>>8);
            }
        Pose(g,"Expression",new Joint(69,54,tip,tip*.17,-Math.Abs(tip)*.23,(x,y)=>Ease(y,83,45)));
    }

    void Eat(Graphics g,double u)
    {
        double t=(5*u+.045*Wave(2*u))%1, food=Ease(u,0,.09)-Ease(u,.91,1);
        double bite=(Ease(t,.02,.39)-Ease(t,.47,.93))*food;
        double jaw=(Ease(t,.31,.52)-Ease(t,.60,.91))*food;
        double cx=noseX[id];
        Pose(g,"Eat",
            new Joint(cx,87,1.8*Wave(u*2)*food,.5*Wave(3*u)*food,3.7*bite-2*food,
                (x,y)=>Around(x,y,cx,78,38,37)*Ease(y,105,94)),
            new Joint(cx,95,-1.2*jaw,0,1.5*jaw,(x,y)=>Around(x,y,cx,96,16,9)));
        for(int j=0;j<5;j++)
        {
            double amount=1-Ease(5*u,j+.35,j+.56);
            if(amount<=0) continue;
            float r=(float)(1.8*amount*food);
            float x=(float)(cx+(j-2)*4*amount);
            float y=(float)(103.5-3.8*(1-amount));
            using(var kibble=new SolidBrush(Color.FromArgb(164+9*j,93+5*j,43)))
                g.FillEllipse(kibble,x-r,y-r,2*r,1.55f*r);
        }
    }

    void Groom(Graphics g,double u)
    {
        double beat=(3*u+.04*Wave(u))%1;
        double lift=Ease(beat,.01,.32)-Ease(beat,.60,.98);
        double lick=Ease(beat,.24,.51)-Ease(beat,.63,.94);
        Pose(g,"Wash",
            new Joint(68,60,-3.8*lick,-.8*lick,2.25*lick,(x,y)=>Ease(y,67,35)),
            new Joint(57,73,8*lift,-1.2*lift,-4.3*lift,(x,y)=>Around(x,y,54,56,20,26)),
            new Joint(62,44,0,0,1.7*lick,(x,y)=>Around(x,y,62,44,10,11)));
    }

    // Plan the descent and rise in image coordinates. The gaze travels on
    // one eased arc, the chest follows, and weight stays on the planted paws.
    // Align both neck positions before handing off between full poses.
    static Joint Settle(double dx,double dy,double headY)
    {
        double stop=headY+dy+8;
        return new Joint(70,60,0,dx,dy,(x,y)=>{
            if(y<=stop) return 1;
            return Clamp((120-y)/(120-stop));
        });
    }

    void Transition(Bitmap frame, string name, double p)
    {
        double fx=71,fy=35;
        switch(name)
        {
            case "Ball": fx=53; fy=91; break;
            case "Eat": fx=noseX[id]; fy=83; break;
            case "Stretch": fx=48; fy=86; break;
            case "Nap": fx=47; fy=94; break;
            case "Wash": fx=65; fy=34; break;
            case "Knock": fy=41; break;
        }
        double a=Ease(p,0,1), dx=fx-71,dy=fy-35;
        double turn=Wave(a*.5);
        if(p<.5)
        {
            using(var g=Canvas(frame))
            {
                g.ScaleTransform(2,2);
                Pose(g,"Sit",Settle(dx*a,dy*a+3*turn,35),
                    new Joint(68,58,-3*turn,0,0,(x,y)=>Ease(y,85,39)));
            }
            return;
        }
        // Never cross-dissolve photographic faces or silhouettes. Hand off
        // at maximum velocity on the same gaze arc, then settle in the shot.
        double prior=1-a;
        using(var g=Canvas(frame))
        {
            g.ScaleTransform(2,2);
            if(name=="Ball")
            {
                g.TranslateTransform(11,8.47f);
                g.ScaleTransform(.93f,.93f);
                Pose(g,"Crouch",Settle(-dx*prior/.93,(-dy*prior+2*turn)/.93,89));
            }
            else if(name=="Wand") Swat(g,-24-9*prior,0,0);
            else if(name=="Stretch" || name=="Eat" || name=="Nap")
            {
                // Keep the rear contour and bowl level while the neck lowers.
                double cx=fx+6, descent=(name=="Nap"?35:31)*prior;
                Pose(g,name,new Joint(cx,fy,5*prior,-dx*prior*.61,-descent,
                    (x,y)=>Ease(x,cx+53,cx+6)*Ease(y,name=="Eat"?101:117,fy-14)*
                    (name=="Stretch"?Ease(y,12,42):1)));
            }
            else if(name=="Knock") KnockPose(g,pawX[id],0,0,0);
            else Pose(g,name,Settle(-dx*prior,-dy*prior+3*turn,fy),
                new Joint(68,55,-3*turn,0,0,(x,y)=>Ease(y,77,41)));
        }
    }
}
