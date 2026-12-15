using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;

// Pack a reviewed sequence of green-screen extractions. All shots use the
// position of the seated cat in frame zero as the anchor, leaving headroom
// above the paws for a real jump. The controls never move with the camera.
static class PackShot
{
    static int Main(string[] args)
    {
        if(args.Length<3)
        {
            Console.Error.WriteLine("PackShot <PNG folder> <output gif> <action> [framing]");
            return 2;
        }
        string name=args[2];
        var files=Directory.GetFiles(args[0],"????.png").OrderBy(x=>x).ToArray();
        if(files.Length<24) throw new InvalidDataException("Missing video frames");
        bool ball=name=="Ball", teaser=name=="Wand", bowl=name=="Knock" || name=="Eat";
        int width=ball?432:teaser?352:280, height=ball?304:teaser?212:172;
        double originalHeight=ball?214:teaser?324:436;
        // Source framing: a 768 x 576 master, cropped on the left for the
        // flying ball. The original pose's front paws align with centre x.
        double originalX=ball?494:teaser?426:bowl?436:382;
        double crop=ball?116:0;
        if(args.Length>3 && args[3]=="wide") {originalHeight=236;originalX=494;}
        int frameIndex=0;
        var film=new FilmGif();
        // After the breathing cycles, return to the original pose by retracing
        // only the initial curl. Never reverse the breathing track itself.
        int take=files.Length;
        int wake=name=="Nap" && take==445?144:0;
        int duration=take+wake;
        for(int i=0;i<duration;i++)
        {
            int index=i<take?i:wake-1-(i-take);
            var path=files[index];
            if(Path.GetFileNameWithoutExtension(path)!=index.ToString("D4")) throw new InvalidDataException("Gap before "+path);
            using(var frame=new Bitmap(path))
            using(var output=new Bitmap(width,height,PixelFormat.Format32bppArgb))
            {
                using(var g=Graphics.FromImage(output))
                {
                    g.InterpolationMode=InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode=PixelOffsetMode.HighQuality;
                    double scale=123.0/originalHeight;
                    double floor=524-.045*originalHeight;
                    float x=(float)(width*.5-(originalX-crop)*scale);
                    float y=(float)(height-6-floor*scale);
                    g.DrawImage(frame,x,y,(float)((768-crop)*scale),(float)(576*scale));
                }
                film.Add(output,2);
            }
            frameIndex++;
        }
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(args[1])));
        film.Save(args[1]);
        Console.WriteLine(name+" "+frameIndex+" frames");
        return 0;
    }
}
