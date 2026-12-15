using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

partial class CatFilms
{
    static readonly string[] Breeds = { "Calico", "Ragdoll", "Siamese", "Tabby", "Blue", "Ginger", "Tuxedo", "Black", "Bangs" };
    readonly Dictionary<string, Bitmap> parts = new Dictionary<string, Bitmap>();
    readonly int id;
    readonly string folder;

    CatFilms(int breed)
    {
        id = breed;
        folder = Path.Combine(Environment.GetEnvironmentVariable("FILM_OUTPUT") ?? "IllustratedFilms", Breeds[id]);
        Directory.CreateDirectory(folder);
        int group = id / 4 + 1, row = id % 4;
        using (var sheet = Sheet(Breeds[id]))
        {
            Cell("Sit", sheet, 3, 0);
            Cell("Blink", sheet, 3, 1, parts["Sit"]);
            Cell("Eat", sheet, 3, 3);
            Cell("Swat", sheet, 3, 4);
        }
        using (var sheet = Sheet("Actions" + group))
        {
            Cell("Stretch", sheet, 4, row * 4 + 1);
            Cell("Wash", sheet, 4, row * 4 + 2);
            Cell("Nap", sheet, 4, row * 4 + 3);
            if (id == 8)
            {
                Cell("Lift", sheet, 4, 4);
                Cell("Tap", sheet, 4, 5);
                Cell("Crouch", sheet, 4, 6);
                Cell("Leap", sheet, 4, 7);
            }
        }
        if (id != 8)
        {
            using (var sheet = Sheet("Knock" + group))
            {
                Cell("Lift", sheet, 4, row * 2);
                Cell("Tap", sheet, 4, row * 2 + 1);
            }
            using (var sheet = Sheet("Pounce" + group))
            {
                int split = group == 1 ? 494 : row == 3 ? 504 : 524;
                var edges = group == 1 ? new[] {0,320,632,944,1254} : new[] {0,328,644,960,1254};
                int top = edges[row], h = edges[row + 1] - top;
                Place("Crouch", sheet, new Rectangle(0, top, split, h), null);
                Place("Leap", sheet, new Rectangle(split, top, sheet.Width-split, h), null);
            }
        }
        foreach(var pair in parts) plates[pair.Key]=ReadPlate(pair.Value);
        plates["Expression"]=new byte[canvas.Length];
    }

    static Bitmap Sheet(string name) { return new Bitmap(Path.Combine("Cats", name + ".png")); }

    void Cell(string name, Bitmap sheet, int cols, int cell, Bitmap match = null)
    {
        double w = (double)sheet.Width / cols;
        Place(name, sheet, new Rectangle((int)(cell%cols*w), (int)(cell/cols*w), (int)w, (int)w), match);
    }

    static int Right(Bitmap b)
    {
        for (int x = b.Width - 1; x > 0; x--)
            for (int y = 170; y < b.Height; y++) if (b.GetPixel(x,y).A > 145) return x;
        return 0;
    }

    void Place(string name, Bitmap sheet, Rectangle rect, Bitmap match)
    {
        using (var src = sheet.Clone(rect, PixelFormat.Format32bppArgb))
        using (var scaled = new Bitmap(252, (int)Math.Round(252.0 * rect.Height / rect.Width)))
        {
            using (var g = Canvas(scaled)) g.DrawImage(src, 0, 0, scaled.Width, scaled.Height);
            if (name == "Swat" || name == "Leap" && id != 8)
            {
                using (var g = Graphics.FromImage(scaled))
                {
                    g.CompositingMode = System.Drawing.Drawing2D.CompositingMode.SourceCopy;
                    if(name=="Swat") g.FillRectangle(Brushes.Transparent, 0, 0, 8, 252);
                    else
                    {
                        g.FillRectangle(Brushes.Transparent,202,scaled.Height-6,50,6);
                        g.FillRectangle(Brushes.Transparent,231,scaled.Height-13,21,13);
                    }
                }
            }
            int bottom = 0, left = 252;
            for (int y = 0; y < scaled.Height; y++)
                for (int x = 0; x < 252; x++)
                    if (scaled.GetPixel(x,y).A >= 150) { bottom = y; left = Math.Min(left, x); }
            int offset = name == "Swat" ? 21-left : name == "Crouch" ? 42-left : name=="Leap" ? 20-left : 16;
            if (match != null) offset = Right(match) - Right(scaled);
            var plate = new Bitmap(284,252);
            using (var g = Graphics.FromImage(plate)) g.DrawImageUnscaled(scaled, offset, 242-bottom);
            parts[name] = plate;
        }
    }

    void Wand(Graphics g,double u)
    {
        double beat=3*u+.045*Wave(u), t=beat%1;
        double reach=Ease(t,.08,.48)-Ease(t,.55,.94);
        double since=Math.Max(0,t-.43);
        double flick=Wave(since*2.55)*Math.Exp(-6*since);
        double enter=Ease(u,0,.09)-Ease(u,.90,1);
        double angle=-24+(39+6*Wave((Math.Floor(beat)+.3)/3))*reach;
        double bellX=30+5*Wave(beat+.11)-5*flick-67*(1-enter);
        double bellY=39-13*reach-6*flick+4*Wave(u);
        double swing=-9*Wave(beat)+24*flick, bend=5*Wave(beat-.06)-9*flick;
        double touch=Ease(t,.28,.435)-Ease(t,.46,.63);
        if(enter>.01) Teaser(g,bellX,bellY,swing,bend,false,touch);
        Swat(g,angle,reach,beat);
        if(enter>.01) Teaser(g,bellX,bellY,swing,bend,true,touch);
    }

    // Keep the dense core tangent to the first toe. The two-DIP layer of
    // loose yarn on the outside compresses under the paw.
    readonly byte[] pixels = new byte[284*252*4];
    double ContactLimit(Bitmap cat,double height,double pressure)
    {
        var rect=new Rectangle(0,0,cat.Width,cat.Height);
        var bits=cat.LockBits(rect,ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
        Marshal.Copy(bits.Scan0,pixels,0,pixels.Length);
        cat.UnlockBits(bits);
        double limit=142;
        double rx=11.1*(1+.04*pressure), ry=11.1*(1-.08*pressure);
        for(int y=0;y<cat.Height;y++)
        {
            double dy=((y+.5)/2-height-pressure)/ry;
            if(Math.Abs(dy)>=1) continue;
            for(int x=0;x<cat.Width;x++)
            {
                if(pixels[(y*cat.Width+x)*4+3]<155) continue;
                limit=Math.Min(limit,x*.5-rx*Math.Sqrt(1-dy*dy));
                break;
            }
        }
        return limit;
    }

    double releaseX;
    void Ball(Bitmap frame,double u)
    {
        double windup=Ease(u,.10,.275)-Ease(u,.275,.39);
        double leap=Clamp((u-.28)/.155);
        double arc=4*leap*(1-leap);
        double hold=Ease(u,.413,.45)-Ease(u,.6,.637);
        double draw=Ease(u,.44,.555)-Ease(u,.566,.635);
        double shift=3.4*windup+3.8*draw;
        using(var g=Canvas(frame))
        {
            g.ScaleTransform(2,2);
            if(u<.325 || u>.743)
            {
                g.TranslateTransform((float)(11+shift),(float)(8.47-6*arc));
                g.ScaleTransform(.93f,.93f);
                Pose(g,"Crouch",
                    new Joint(50,100,3.1*Wave(u*2),-3*windup,4.4*windup,(x,y)=>Around(x,y,50,87,49,41)),
                    new Joint(99,112,0,0,-4*windup,(x,y)=>Around(x,y,94,57,45,48)));
            }
            else
            {
                g.TranslateTransform((float)(21.2+shift),(float)(14.52-9*arc));
                g.ScaleTransform(.88f,.88f);
                Pose(g,"Leap",
                    new Joint(64,101,-6*arc,0,-3*arc,(x,y)=>Ease(x,101,50)),
                    new Joint(94,90,8*Wave(2*u),0,0,(x,y)=>Ease(x,78,112)*Ease(y,109,79)),
                    new Joint(51,105,-3*hold,-2*hold,0,(x,y)=>Ease(x,56,24)*Ease(y,98,112)));
            }
        }
        double approach=Clamp((u-.025)/.407), leave=Clamp((u-.62)/.33);
        double h=108-8*Math.Abs(Wave(1.5*approach))*Math.Pow(1-approach,1.4)
            -10*Math.Abs(Wave(1.58*leave))*Math.Pow(1-leave,1.7);
        double bound=ContactLimit(frame,h,hold);
        double ballCenter=Math.Min(bound,-17+39*approach*(1.43-.43*approach)+4*draw);
        if(u>=.428 && u<=.62) ballCenter=bound;
        if(u<=.62) releaseX=ballCenter;
        else ballCenter=Math.Min(bound,releaseX-(releaseX+17)*leave*(1.5-.5*leave));
        using(var cat=(Bitmap)frame.Clone())
        using(var g=Canvas(frame))
        {
            g.Clear(Color.Transparent);
            g.ScaleTransform(2,2);
            Yarn(g,ballCenter,h,hold);
            Paint(g,cat);
        }
    }

    void Knock(Graphics g,double u)
    {
        // The original empty bowl is behind the paw. Only the shoulder and
        // wrist follow the moving target; the torso and other leg stay put.
        double beat=(3*u+.05*Wave(u))%1;
        double down=Ease(beat,.18,.40)-Ease(beat,.47,.87);
        double since=Math.Max(0,beat-.4);
        double ring=Wave(since*4)*Math.Exp(-10*since);
        double rim=pawX[id], up=1-down;
        double lift=up*(Ease(u,0,.088)-Ease(u,.910,1));
        KnockPose(g,rim,lift,ring,down);
        if(since>0 && since<.32)
        {
            double f=since/.32;
            using(var p=new Pen(Color.FromArgb((int)(240*(1-f)),233,157,41),1.8f))
            {
                p.StartCap=p.EndCap=System.Drawing.Drawing2D.LineCap.Round;
                float x=(float)(rim-23-f*4);
                g.DrawLine(p,x-4,94,x,99);
                g.DrawLine(p,x-7,104,x-2,105);
                g.DrawLine(p,x-5,113,x,110);
            }
        }
    }

    void Scene(Graphics g,string name,double u)
    {
        switch(name)
        {
            case "Wand": Wand(g,u); break;
            case "Knock": Knock(g,u); break;
            case "Blink": Eyes(g,Ease(u,0,.37)-Ease(u,.48,1),0); break;
            case "Eat": Eat(g,u); break;
            case "Wash": Groom(g,u); break;
            case "Pet":
                Eyes(g,Ease(u,.02,.24)-Ease(u,.73,.98),-6*Wave(u)*Wave(.5*u));
                var hold=g.Save();
                g.TranslateTransform(109,(float)(53-37*u));
                float zoom=(float)(Ease(u,.04,.25)-Ease(u,.77,1));
                if(zoom>0)
                {
                    g.ScaleTransform(zoom,zoom);
                    using(var heart=new System.Drawing.Drawing2D.GraphicsPath())
                    using(var pink=new SolidBrush(Color.FromArgb(239,81,86)))
                    {
                        heart.AddBezier(0,5,-20,-7,-5,-15,0,-8);
                        heart.AddBezier(0,-8,5,-15,20,-7,0,5);
                        g.FillPath(pink,heart);
                        g.DrawPath(Pens.White,heart);
                    }
                }
                g.Restore(hold);
                break;
            case "Nap":
                Pose(g,name,new Joint(83,106,0,0,-2*Wave(2.5*u),(x,y)=>Around(x,y,87,64,50,53)),
                    new Joint(49,84,5*Wave(10*u)*Around(u,0,.64,0,.12,1),0,0,(x,y)=>Around(x,y,51,71,21,21)));
                break;
            case "Stretch":
                double bow=Ease(u,0,.4)-Ease(u,.57,1);
                Pose(g,name,new Joint(80,54,7*Wave(u),0,2*bow,(x,y)=>Ease(y,65,36)),
                    new Joint(72,99,5*bow,-4*bow,4*bow,(x,y)=>Ease(y,117,99)*Ease(y,45,73)*Ease(x,85,57)),
                    new Joint(98,106,-2*bow,3*bow,-4*bow,(x,y)=>Ease(y,115,82)*Ease(x,64,94)));
                break;
        }
    }

    void Bake(string name,int count)
    {
        var film=new FilmGif();
        int lead=name=="Blink"||name=="Pet"?0:name=="Ball"||name=="Eat"||name=="Nap"||name=="Stretch"?38:27;
        for(int i=0;i<count;i++)
        {
            int edge=Math.Min(i,count-1-i);
            double u=Clamp((double)(i-lead)/(count-2*lead-1));
            using(var frame=new Bitmap(Width,Height,Format))
            using(var output=new Bitmap(213,189))
            {
                if(edge<lead) Transition(frame,name,(double)edge/lead);
                else if(name=="Ball") Ball(frame,u);
                else using(var g=Canvas(frame))
                {
                    g.ScaleTransform(2,2);
                    Scene(g,name,u);
                }
                using(var g=Canvas(output)) g.DrawImage(frame,0,0,213,189);
                film.Add(output,2);
            }
        }
        film.Save(Path.Combine(folder,name+".gif"));
    }

    void BakeAll()
    {
        Bake("Blink",24); Bake("Ball",270); Bake("Eat",212); Bake("Wand",288);
        Bake("Knock",228); Bake("Wash",240); Bake("Pet",115); Bake("Stretch",204); Bake("Nap",330);
        foreach(var img in parts.Values) img.Dispose();
        Console.WriteLine(Breeds[id]+" complete");
    }

    static void Main(string[] args)
    {
        var selected=Enumerable.Range(0,9).Where(i=>args.Length==0 || args.Contains(Breeds[i]));
        Parallel.ForEach(selected,new ParallelOptions{MaxDegreeOfParallelism=5},i=>new CatFilms(i).BakeAll());
    }
}
