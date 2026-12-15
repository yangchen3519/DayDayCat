using System;
using System.Collections.Generic;
using System.Drawing;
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
        folder = Path.Combine("Films", Breeds[id]);
        Directory.CreateDirectory(folder);
        int group = id / 4 + 1, row = id % 4;
        using (var sheet = Sheet(Breeds[id]))
        {
            Cell("Sit", sheet, 3, 0);
            Cell("Blink", sheet, 3, 1, parts["Sit"]);
            Cell("Pet", sheet, 3, 2, parts["Sit"]);
            Cell("Eat", sheet, 3, 3);
            Cell("Swat", sheet, 3, 4);
            Cell("Look", sheet, 3, 5);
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
            }
        }

        // The visible foreleg and its shoulder overlap inside the chest. A
        // narrow underlayer of the same cat keeps the fur behind the elbow.
        Cut("Arm","Swat",(x,y)=>Ease(x,60,49)*Ease(y,.52*x+23,.52*x+30)*Ease(y,79,70));
        Cut("Body","Swat",(x,y)=>Ease(x+11*Ease(y,65,84)+36*Ease(y,84,98)+19*Ease(y,54,30),41,49));
        Cut("Chin","Look",(x,y)=>Ease(y+.019*(x-68)*(x-68),68,55));
        Cut("Feet","Sit",(x,y)=>Ease(y-.018*(x-68)*(x-68),46,58));
        // The dish stays fixed. Use the bare rim from the raised-paw photo,
        // with the unoccluded shoulder and head from the contact photograph.
        double px=PawX;
        Cut("Bowl","Lift",(x,y)=>Math.Max(Ease(y,82,90),Ease(x+.3*(y-80),px-10,px-4)*Ease(y,59,70)));
        Cut("Shoulder","Tap",(x,y)=>Math.Max(Ease(x,px+8,px+13),Ease(y,78,66)));
        Cut("Paw","Tap",(x,y)=>Ease(Math.Abs(x-px),12.4,9.6)*Ease(y,52,65)*
            Ease(y+.057*(x-px)*(x-px),id==8?102:105,id==8?99:103));
        foreach(var name in new[]{"Eat","Wash","Pet","Stretch","Nap"})
        {
            double neck=name=="Eat"?95:name=="Wash"||name=="Pet"?56:102;
            double cx=name=="Eat"?55:name=="Wash"||name=="Pet"?69:46;
            Cut(name+"Head",name,(x,y)=>Ease(y,neck+7,neck-2)*Ease(Math.Abs(x-cx),40,29));
            Cut(name+"Base",name,(x,y)=>Math.Max(Ease(y,neck-17,neck-8),Ease(Math.Abs(x-cx),26,35)));
        }
    }
    double PawX { get { return id<4?53:id==8?51:45; } }
    static Bitmap Sheet(string name) { return new Bitmap(Path.Combine("Cats", name + ".png")); }
    void Cut(string name, string from, Func<double,double,double> mask) { parts[name] = Layer(parts[from], mask); }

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
            if (name == "Swat")
            {
                using (var g = Graphics.FromImage(scaled))
                {
                    g.CompositingMode = System.Drawing.Drawing2D.CompositingMode.SourceCopy;
                    g.FillRectangle(Brushes.Transparent, 0, 0, 8, 252);
                }
            }
            int bottom = 0, left = 252;
            for (int y = 0; y < scaled.Height; y++)
                for (int x = 0; x < 252; x++)
                    if (scaled.GetPixel(x,y).A >= 150) { bottom = y; left = Math.Min(left, x); }
            int offset = name == "Swat" ? 21-left : name == "Crouch" ? 59-left : 16;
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
        double angle=-36+(40+7*Wave((Math.Floor(beat)+.3)/3))*reach;
        double bellX=29+5*Wave(beat+.11)-7*flick-67*(1-enter);
        double bellY=39-13*reach-6*flick+4*Wave(u);
        if (enter>.01) Teaser(g,bellX,bellY,-11*Wave(beat)+31*flick,5*Wave(beat-.06)-9*flick);
        var hold=g.Save();
        g.TranslateTransform(72,118);
        g.RotateTransform((float)(.6-3.8*reach));
        g.TranslateTransform(-72,-118);
        Paint(g,parts["Body"]);
        Paint(g,parts["Arm"],0,0,angle,51,66);
        g.Restore(hold);
    }

    void Ball(Graphics g,double u)
    {
        // Track the incoming ball, dip at the haunches, catch it with the
        // near paw, pull it in and bat it back out in the same direction.
        double prepare=Ease(u,.12,.29)-Ease(u,.29,.41);
        double jump=Clamp((u-.29)/.16);
        double flight=4*jump*(1-jump);
        double lunge=Ease(u,.29,.45)-Ease(u,.67,.85);
        double draw=Ease(u,.46,.59)-Ease(u,.60,.71);
        double grip=Ease(u,.409,.45)-Ease(u,.65,.71);
        double arrive=Clamp((u-.035)/.415), leave=Clamp((u-.672)/.302);
        double x=-17+36*arrive*(1.37-.37*arrive)+6*draw-39*leave*(1.5-.5*leave);
        double bounce=11*Math.Abs(Wave(1.76*arrive))*Math.Pow(1-arrive,1.6)
            +9*Math.Abs(Wave(1.55*leave))*Math.Pow(1-leave,1.8);
        double offset=6*prepare-5*lunge+3*draw;
        double lift=-6*flight;
        // The same photographed paw emerges from underneath the chest.
        // Rotation ends at the top of the ball before the outward stroke.
        double extend=Ease(u,.31,.437)-Ease(u,.69,.84);
        double shoulder=64-12*extend+offset;
        double angle=10+45*extend-6*draw;
        if (extend>0) Paint(g,parts["Paw"],shoulder-PawX,15+4*grip+lift,angle,PawX,69);
        Paint(g,parts["Crouch"],offset,lift,4*flight-2.2*prepare+1.4*Wave(2*u),89,115);
        Yarn(g,x,108-bounce,grip);
        if(extend>0)
        {
            var state=g.Save();
            using(var contact=new System.Drawing.Drawing2D.GraphicsPath())
            {
                contact.AddEllipse((float)x-13.6f,(float)(108-bounce)-13.6f,27.2f,27.2f);
                g.SetClip(contact);
                Paint(g,parts["Paw"],shoulder-PawX,15+4*grip+lift,angle,PawX,69);
            }
            g.Restore(state);
        }
    }

    void Knock(Graphics g,double u)
    {
        double beat=(3*u+.05*Wave(u))%1;
        double down=Ease(beat,.21,.45)-Ease(beat,.56,.9);
        double ring=beat<.45?0:Wave((beat-.45)*4)*Math.Exp(-9*(beat-.45));
        Paint(g,parts["Bowl"],1.2*ring);
        Paint(g,parts["Shoulder"],0,.55*down,-1.4*down,74,95);
        if(down>0)
        {
            using(var shade=new SolidBrush(Color.FromArgb((int)(54*down),30,45,48)))
                g.FillEllipse(shade,(float)PawX-11,101,21,5);
        }
        Paint(g,parts["Paw"],.6*ring,-7+9*down,17*(1-down),PawX+4,63);
    }

    void Nod(Graphics g,string name,double angle,double dy,double pivotX,double pivotY)
    {
        Paint(g,parts[name+"Base"]);
        Paint(g,parts[name+"Head"],0,dy,angle,pivotX,pivotY);
    }

    void Scene(Graphics g,string name,double u)
    {
        switch(name)
        {
            case "Wand": Wand(g,u); break;
            case "Ball": Ball(g,u); break;
            case "Knock": Knock(g,u); break;
            case "Blink": Paint(g,parts["Blink"],0,0,.8*Wave(.5*u),70,108); break;
            case "Eat": Nod(g,name,2*Wave(5*u),-1.1+1.6*Wave(5*u+.14),55,95); break;
            case "Wash": Nod(g,name,-2+4.6*Wave(3*u),1.7*Wave(3*u+.24),66,54); break;
            case "Pet":
                Nod(g,name,-4*Wave(u),-1.2*Wave(2*u),68,55);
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
            case "Nap": Nod(g,name,1.6*Wave(2*u),-.9*Wave(2*u),47,100); break;
            case "Stretch": Nod(g,name,7*Wave(.5*u),2*Wave(.5*u),49,99); break;
        }
    }

    // All nine clips join on the precise same seated exposure. Ease into a
    // low shot with the original downward glance, pivoting above planted feet.
    void Bake(string name,int count,int delay)
    {
        var film=new FilmGif();
        bool low=name=="Ball"||name=="Stretch"||name=="Eat"||name=="Nap";
        int transition=name=="Blink"?7:low?Math.Max(5,36/delay):Math.Max(3,20/delay);
        for(int i=0;i<count;i++)
        {
            int edge=Math.Min(i,count-1-i);
            double u=Clamp((double)(i-transition)/(count-2*transition-1));
            double fade=Ease(edge,low?transition*.61:0,transition);
            using(var frame=new Bitmap(284,252))
            using(var output=new Bitmap(213,189))
            {
                using(var g=Canvas(frame))
                {
                    g.ScaleTransform(2,2);
                    if(fade==1) Scene(g,name,u);
                    else if(low && edge>0)
                    {
                        double dip=Ease(edge,0,transition*.89);
                        Paint(g,parts["Feet"]);
                        Paint(g,parts["Chin"],-14*dip,36*dip,-7*dip,64,55);
                    }
                    else Paint(g,parts["Sit"]);
                }
                if(low && edge>0 && edge<transition*.42)
                    Mix(frame,parts["Sit"],1-Ease(edge,0,transition*.42));
                if(fade>0 && fade<1)
                {
                    using(var alt=new Bitmap(284,252))
                    {
                        using(var g=Canvas(alt)) { g.ScaleTransform(2,2); Scene(g,name,u); }
                        Mix(frame,alt,fade);
                    }
                }
                using(var g=Canvas(output)) g.DrawImage(frame,0,0,213,189);
                film.Add(output,delay);
            }
        }
        film.Save(Path.Combine(folder,name+".gif"));
    }
    void BakeAll()
    {
        Bake("Wand",128,3); Bake("Ball",120,3); Bake("Knock",100,3);
        Bake("Blink",24,2); Bake("Pet",48,3); Bake("Eat",80,3);
        Bake("Wash",80,4); Bake("Nap",132,4); Bake("Stretch",64,4);
        foreach (var img in parts.Values) img.Dispose();
        Console.WriteLine(Breeds[id]+" complete");
    }
    static void Main(string[] args)
    {
        var selected=Enumerable.Range(0,9).Where(i=>args.Length==0 || args.Contains(Breeds[i]));
        Parallel.ForEach(selected,new ParallelOptions{MaxDegreeOfParallelism=5},i=>new CatFilms(i).BakeAll());
    }
}
