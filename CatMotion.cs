using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DayDayUP
{
    public partial class Widget
    {
        // Keep this order in sync with the rows in the shared action sheets.
        static readonly string[] Breeds = { "Calico", "Ragdoll", "Siamese", "Tabby", "Blue", "Ginger", "Tuxedo", "Black", "Bangs" };
        static readonly string[] BreedNames = { "三花", "灰白布偶", "暹罗", "虎皮", "英短蓝猫", "橘白", "奶牛猫", "黑猫", "八嘎猫" };
        static string BreedName(string id) { return BreedNames[Array.IndexOf(Breeds, id)]; }

        enum Activity { Rest, Blink, Pet, Eat, Wand, Ball, Stretch, Wash, Nap, Knock }
        enum Pose { Sit, Blink, Paw, Eat, Swat, Look, Reach, Stretch, Wash, Nap, Lift, Tap, Crouch, Leap, CrouchRight, LeapRight }
        readonly Dictionary<Pose, Sprite> poses = new Dictionary<Pose, Sprite>();
        readonly Dictionary<string, BitmapSource> portraits = new Dictionary<string, BitmapSource>();
        // Neighbouring tails and ears enter the corners of a few tightly packed cells.
        static readonly Geometry LeapBounds = Geometry.Parse("M0 0 H126 V36 L112 48 H99 V60 H0 Z");
        static readonly Geometry ReachBounds = Geometry.Parse("M0 0 H126 V126 H78 V124 H50 V126 H0 Z");
        static readonly Geometry SwatBounds = new RectangleGeometry(new Rect(4, 0, 122, 126));
        string activeBreed;
        Activity activity;

        static BitmapSource Crop(BitmapSource sheet, int x, int y, int width, int height)
        {
            var frame = new CroppedBitmap(sheet, new Int32Rect(x, y, width, height));
            frame.Freeze();
            return frame;
        }

        BitmapSource Portrait(string breed)
        {
            BitmapSource image;
            if (!portraits.TryGetValue(breed, out image))
                portraits[breed] = image = Crop(LoadBitmap(breed + ".png", 324), 0, 0, 108, 108);
            return image;
        }

        void ShowBreed(string breed)
        {
            if (cat == null) return;
            if (Array.IndexOf(Breeds, breed) < 0) breed = Breeds[0];
            if (breed == activeBreed) return;
            cat.Title = "DayDayUP · " + BreedName(breed);
            activeBreed = breed;
            poses.Clear();
            ReadCells(breed, 3, 0, Pose.Sit, 6);
            Prepare(activity);
            Animate(elapsed.Elapsed.TotalSeconds);
        }

        // Decode the selected breed on demand, at more than twice its desktop size.
        void ReadCells(string atlas, int columns, int first, Pose start, int count)
        {
            const int size = 288;
            var sheet = LoadBitmap(atlas + ".png", size * columns);
            for (int i = 0; i < count; i++)
            {
                int x = (first + i) % columns * size;
                int y = (first + i) / columns * size;
                var image = Crop(sheet, x, y, size, Math.Min(size, sheet.PixelHeight - y));
                poses[start + i] = new Sprite(image, start + i);
            }
        }

        Sprite Frame(Pose pose)
        {
            if (!poses.ContainsKey(pose))
            {
                int index = Array.IndexOf(Breeds, activeBreed);
                int group = index / 4 + 1, row = index % 4;
                if (group == 3) ReadCells("Actions3", 4, 0, Pose.Reach, 8);
                else if (pose == Pose.Lift || pose == Pose.Tap)
                    ReadCells("Knock" + group, 4, row * 2, Pose.Lift, 2);
                else if (pose == Pose.Crouch || pose == Pose.Leap)
                {
                    // The outstretched cat takes more of the row than its crouch.
                    var sheet = LoadBitmap("Pounce" + group + ".png", 627);
                    int split = group == 1 ? 247 : row == 3 ? 252 : 262;
                    var boundaries = group == 1 ? new[] { 0, 160, 316, 472, 627 } : new[] { 0, 164, 322, 480, 627 };
                    int top = boundaries[row], bottom = boundaries[row + 1];
                    poses[Pose.Crouch] = new Sprite(Crop(sheet, 0, top, split, bottom - top), Pose.Crouch);
                    poses[Pose.Leap] = new Sprite(Crop(sheet, split, top, 627 - split, bottom - top), Pose.Leap);
                }
                else ReadCells("Actions" + group, 4, row * 4, Pose.Reach, 4);
            }
            return poses[pose];
        }

        // Decode before starting the clock so loading a new sheet can't skip the wind-up.
        void Prepare(Activity next)
        {
            if (next == Activity.Wand || next == Activity.Stretch || next == Activity.Nap || next == Activity.Wash)
                Frame(Pose.Reach);
            if (next == Activity.Ball || next == Activity.Stretch || next == Activity.Nap)
                Frame(Pose.Crouch);
            if (next == Activity.Knock) Frame(Pose.Lift);
        }

        void Perform(Activity next)
        {
            if (cat == null || eating) return;
            Prepare(next);
            // A second input can arrive before the first hand-off even paints.
            if (interrupted.Action == Activity.Rest || current.Time >= .08) interrupted = current;
            activity = next;
            if (next != Activity.Rest)
            {
                if (!elapsed.IsRunning) CompositionTarget.Rendering += RenderMotion;
                elapsed.Restart();
            }
            Animate(0);
        }

        void RenderMotion(object sender, EventArgs args)
        {
            Animate(elapsed.Elapsed.TotalSeconds);
        }

        void StopMotion()
        {
            CompositionTarget.Rendering -= RenderMotion;
            elapsed.Reset();
            activity = Activity.Rest;
        }

        // Sample the motion in seconds, independently of the refresh rate. Each
        // change has a short overlap. Weight shifts continue across pose changes.
        struct Motion
        {
            public Activity Action;
            public Pose From, To;
            public double Time, Blend, X, Dip, Lean, Lift, Arm;
            public double LookX, LookY, Tap;

            public void Change(Pose pose, double start, double end)
            {
                if (Time < start) return;
                From = To;
                To = pose;
                Blend = Ease(Time, start, end);
            }
        }

        Motion current, interrupted;
        static double Ease(double t, double start, double end)
        {
            double v = Math.Max(0, Math.Min(1, (t - start) / (end - start)));
            return v * v * (3 - 2 * v);
        }

        static double Wave(double cycles) { return Math.Sin(2 * Math.PI * cycles); }

        void Animate(double t)
        {
            var m = new Motion { Action = activity, Time = t };
            double duration = 0;
            double bowlX = 0;
            switch (activity)
            {
                case Activity.Blink:
                    duration = .26;
                    m.Change(Pose.Blink, 0, .08);
                    m.Change(Pose.Sit, .15, duration);
                    break;
                case Activity.Pet:
                    duration = 1.5;
                    m.Change(Pose.Blink, 0, .1);
                    m.Change(Pose.Paw, .22, .36);
                    m.Change(Pose.Blink, 1.13, 1.3);
                    m.Change(Pose.Sit, 1.38, duration);
                    m.Lean = -3 * Wave(t / duration) * Wave(.5 * t / duration);
                    m.Dip = 3 * Math.Pow(Wave(t / duration), 2);
                    break;
                case Activity.Eat:
                    duration = 2.7;
                    m.Change(Pose.Look, .02, .15);
                    m.Change(Pose.Eat, .24, .37);
                    m.Change(Pose.Look, 2.3, 2.45);
                    m.Change(Pose.Sit, 2.56, duration);
                    m.LookY = 28 * (Ease(t, .06, .34) - Ease(t, 2.36, 2.63));
                    m.Dip = (1.5 - 1.5 * Math.Cos((t - .36) * Math.PI * 5)) *
                        (Ease(t, .35, .48) - Ease(t, 2.15, 2.33));
                    break;
                case Activity.Wand:
                    duration = 4 * CatScene.Swing;
                    PlayFeathers(ref m);
                    break;
                case Activity.Ball:
                    duration = CatScene.BallEnd;
                    ChaseYarn(ref m);
                    break;
                case Activity.Stretch:
                case Activity.Nap:
                    bool nap = activity == Activity.Nap;
                    duration = nap ? 6 : 2.4;
                    m.Change(nap ? Pose.Blink : Pose.Look, 0, .14);
                    if (nap) m.Change(Pose.Look, .22, .35);
                    double down = nap ? .48 : .26;
                    m.Change(Pose.Crouch, down, down + .13);
                    m.Change(nap ? Pose.Nap : Pose.Stretch, down + .25, down + .41);
                    if (nap) m.Change(Pose.Stretch, 4.86, 5.04);
                    m.Change(Pose.Crouch, duration - .58, duration - .44);
                    m.Change(Pose.Look, duration - .37, duration - .23);
                    m.Change(Pose.Sit, duration - .14, duration);
                    m.LookY = 32 * (Ease(t, down - .2, down + .1) - Ease(t, duration - .34, duration - .04));
                    m.LookX = -.35 * m.LookY;
                    double stretch = Ease(t, nap ? 4.9 : .52, duration - .87) - Ease(t, duration - .82, duration - .42);
                    m.X = -5 * stretch;
                    m.Dip = 4 * stretch + (nap ? 2 * Math.Pow(Wave((t - .7) / 3), 2) *
                        (Ease(t, .6, .9) - Ease(t, 4.6, 4.9)) : 0);
                    break;
                case Activity.Wash:
                    duration = 3.1;
                    m.Change(Pose.Blink, 0, .1);
                    m.Change(Pose.Wash, .14, .29);
                    m.Change(Pose.Blink, 2.76, 2.94);
                    m.Change(Pose.Sit, 2.97, duration);
                    double lick = Ease(t, .2, .4) - Ease(t, 2.68, 2.89);
                    m.Lean = lick * (2.1 * Wave(t / .83) - 1);
                    m.Dip = lick * (2.5 - 2.4 * Wave(t / .83 + .17));
                    break;
                case Activity.Knock:
                    duration = 3;
                    m.Change(Pose.Lift, 0, .16);
                    double beat = t % .75;
                    double start = t - beat;
                    m.Change(Pose.Tap, start + .25, start + .38);
                    if (start < 2.25) m.Change(Pose.Lift, start + .55, start + .7);
                    m.Change(Pose.Sit, 2.84, duration);
                    m.Dip = 3 * (Ease(beat, .2, .4) - Ease(beat, .43, .68));
                    m.Tap = (beat - .38) / .3;
                    if (m.Tap >= 0 && m.Tap < 1)
                        bowlX = 2 * (1 - m.Tap) * Wave(2 * m.Tap);
                    break;
            }
            if (t >= duration)
            {
                StopMotion();
                m = interrupted = new Motion();
                bowlX = 0;
                bowl.IsEnabled = true;
            }
            if (bowlX != 0) bowl.RenderTransform = new TranslateTransform(bowlX, 0);
            else if (bowl.RenderTransform != Transform.Identity) bowl.RenderTransform = Transform.Identity;
            current = m;
            kitten.InvalidateVisual();
        }

        static void PlayFeathers(ref Motion m)
        {
            double t = m.Time;
            m.Change(Pose.Swat, .12, .25);
            for (int i = 1; i < 4; i += 2)
            {
                double hit = CatScene.WandHit + i * CatScene.Swing;
                m.Change(Pose.Paw, hit - .53, hit - .4);
                m.Change(Pose.Reach, hit - .15, hit - .03);
                m.Change(Pose.Paw, hit + .23, hit + .38);
                if (i == 1) m.Change(Pose.Swat, hit + .57, hit + .72);
            }
            m.Change(Pose.Sit, 4 * CatScene.Swing - .24, 4 * CatScene.Swing - .04);
            double beat = t % CatScene.Swing - CatScene.WandHit;
            double reach = Ease(beat, -.26, .035) - Ease(beat, .1, .49);
            double ready = Ease(t, 0, .22) - Ease(t, 4 * CatScene.Swing - .25, 4 * CatScene.Swing);
            m.Arm = -44 + 49 * reach;
            m.Lean = ready * (1.4 - 4.3 * reach);
            m.Dip = ready * (3.2 - 3 * reach);
        }

        static void ChaseYarn(ref Motion m)
        {
            double t = m.Time, first = CatScene.FirstHit, second = CatScene.SecondHit;
            double turn = (first + second) / 2;
            m.Change(Pose.Look, .06, .2);
            m.Change(Pose.Crouch, .39, .53);
            m.Change(Pose.Leap, first - .25, first - .17);
            m.Change(Pose.Crouch, first + .19, first + .28);
            m.Change(Pose.Look, turn - .23, turn - .1);
            m.Change(Pose.CrouchRight, turn + .1, turn + .23);
            m.Change(Pose.LeapRight, second - .25, second - .17);
            m.Change(Pose.CrouchRight, second + .19, second + .28);
            m.Change(Pose.Look, second + .72, second + .87);
            m.Change(Pose.Sit, second + 1.1, second + 1.27);

            // Follow the yarn with the head while the hind feet stay planted.
            m.LookY = 36 * (Ease(t, .12, .5) - Ease(t, second + .78, second + 1.16));
            m.LookX = 4 * Ease(t, .06, .22) - 16 * Ease(t, .22, .55) +
                24 * Ease(t, turn - .2, turn + .2) - 12 * Ease(t, second + .76, second + 1.12);

            double dt = t - (t < turn ? first : second);
            double spring = Ease(dt, -.29, -.02);
            double gather = Ease(dt, -.54, -.29) - spring;
            double land = spring - Ease(dt, .1, .4);
            m.X = (t < turn ? 1 : -1) * (9 * gather - 4 * land);
            m.Dip = 4 * gather + 2 * (Ease(dt, -.03, .05) - Ease(dt, .06, .26));
            double flight = Math.Max(0, Math.Min(1, (dt + .28) / .28));
            m.Lift = 4 * 10 * flight * (1 - flight);
        }

        // Transparent padding differs even between neighbouring atlas cells.
        // Register each drawing once, using opaque pixels rather than stray hairs.
        sealed class Sprite
        {
            public readonly BitmapSource Image;
            public readonly double Height, Left, Right, Floor;
            public readonly Geometry Clip;

            public Sprite(BitmapSource image, Pose pose)
            {
                Image = image;
                int w = image.PixelWidth, h = image.PixelHeight;
                double scale = 126.0 / w;
                Height = h * scale;
                Clip = pose == Pose.Leap && w > h ? LeapBounds : pose == Pose.Reach ? ReachBounds :
                    pose == Pose.Swat ? SwatBounds : null;
                var pixels = new byte[w * h * 4];
                new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0).CopyPixels(pixels, 4 * w, 0);
                int left = w, right = 0, bottom = 0;
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        if (pixels[(y * w + x) * 4 + 3] < 150) continue;
                        if (Clip != null && (x < left || x > right || y > bottom) &&
                            !Clip.FillContains(new Point(x * scale, y * scale))) continue;
                        left = Math.Min(left, x);
                        right = Math.Max(right, x);
                        bottom = Math.Max(bottom, y);
                    }
                Floor = bottom * scale;
                Left = left * scale;
                Right = right * scale;
            }

            public void Draw(DrawingContext dc)
            {
                if (Clip != null) dc.PushClip(Clip);
                dc.DrawImage(Image, new Rect(0, 0, 126, Height));
                if (Clip != null) dc.Pop();
            }
        }

        void DrawScene(DrawingContext dc)
        {
            // Keep clicking and dragging stable while the silhouette moves.
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(8, 0, 126, 126));
            double blend = interrupted.Action == Activity.Rest ? 1 : Ease(current.Time, 0, .16);
            if (blend < 1)
            {
                dc.PushOpacity(1 - blend * blend);
                DrawMotion(dc, interrupted);
                dc.Pop();
            }
            if (blend < 1) dc.PushOpacity(blend * (2 - blend));
            DrawMotion(dc, current);
            if (blend < 1) dc.Pop();
        }

        void DrawMotion(DrawingContext dc, Motion m)
        {
            var ball = m.Action == Activity.Ball ? CatScene.YarnAt(m.Time) : new CatScene.YarnState();
            kitten.Ground(dc, m.X, m.Lift);
            if (m.Action == Activity.Wand) kitten.Wand(dc, m.Time);
            if (m.Action == Activity.Ball) kitten.Ball(dc, ball, true);
            if (m.Blend < 1) DrawPose(dc, m.From, m, 1 - m.Blend * m.Blend);
            if (m.Blend > 0) DrawPose(dc, m.To, m, m.Blend * (2 - m.Blend));
            if (m.Action == Activity.Ball) kitten.Ball(dc, ball, false);
            if (m.Action == Activity.Pet) kitten.Heart(dc, m.Time / 1.5);
            if (m.Action == Activity.Knock && m.Tap >= 0 && m.Tap < 1) kitten.Tap(dc, m.Tap);
            if (m.Action == Activity.Nap && m.Time >= .9 && m.Time < 4.8)
                kitten.Sleep(dc, (m.Time - .9) % 1.3 / 1.3);
        }

        // Articulate the raised foreleg at the shoulder. The overlap is inside
        // the chest, so the body and planted feet don't swing with the paw.
        static readonly Geometry Foreleg = Geometry.Parse("M4 30 H22 Q27 46 42 54 C57 59 53 77 41 74 L24 67 H4 Z");
        static readonly Geometry Torso = Geometry.Parse("M4 0 H126 V126 H4 V95 C26 95 32 80 38 71 Q43 50 37 38 H4 Z");
        static readonly Brush Neck = new LinearGradientBrush(Colors.Black, Colors.Transparent,
            new Point(0, .81), new Point(0, 1));

        void DrawPose(DrawingContext dc, Pose pose, Motion m, double opacity)
        {
            bool right = pose == Pose.CrouchRight || pose == Pose.LeapRight;
            if (right) pose = pose == Pose.LeapRight ? Pose.Leap : Pose.Crouch;
            var sprite = Frame(pose);
            double x = 8;
            if (pose == Pose.Blink || pose == Pose.Paw)
                x += Frame(Pose.Sit).Right - sprite.Right;
            if (pose == Pose.Leap) x = 15 - sprite.Left;
            if (pose == Pose.Tap) x += Frame(Pose.Lift).Left - sprite.Left;
            if (pose == Pose.Swat) x += 7 - sprite.Left;
            var matrix = Matrix.Identity;
            matrix.Translate(x, 121 - sprite.Floor);
            if (right) matrix.ScaleAt(-1, 1, 71, 121);
            matrix.ScaleAt(1, 1 - m.Dip / sprite.Floor, 71, 121);
            matrix.RotateAt(m.Lean, 71, 121);
            matrix.Translate(m.X, -m.Lift);
            if (opacity < 1) dc.PushOpacity(opacity);
            dc.PushTransform(new MatrixTransform(matrix));
            if (pose == Pose.Swat)
            {
                dc.PushClip(Torso);
                sprite.Draw(dc);
                dc.Pop();
                dc.PushTransform(new RotateTransform(m.Arm, 43, 65));
                dc.PushClip(Foreleg);
                sprite.Draw(dc);
                dc.Pop();
                dc.Pop();
            }
            else if (pose == Pose.Look)
            {
                // The unused sixth cell looks down at a dish. Use its head
                // above the seated legs so the cat can track a toy at floor level.
                var body = Frame(Pose.Sit);
                double neck = 40 + m.LookY;
                var shoulders = new StreamGeometry();
                using (var c = shoulders.Open())
                {
                    c.BeginFigure(new Point(0, 126), true, true);
                    c.BezierTo(new Point(28, 100), new Point(23, neck), new Point(61, neck), false, false);
                    c.BezierTo(new Point(93, neck), new Point(97, 100), new Point(126, 95), false, false);
                    c.LineTo(new Point(126, 126), false, false);
                }
                dc.PushClip(shoulders);
                dc.PushTransform(new TranslateTransform(0, sprite.Floor - body.Floor));
                body.Draw(dc);
                dc.Pop();
                dc.Pop();
                dc.PushTransform(new TranslateTransform(m.LookX, m.LookY));
                dc.PushOpacityMask(Neck);
                dc.PushClip(new RectangleGeometry(new Rect(0, 0, 126, 66)));
                sprite.Draw(dc);
                dc.Pop();
                dc.Pop();
                dc.Pop();
            }
            else sprite.Draw(dc);
            dc.Pop();
            if (opacity < 1) dc.Pop();
        }
    }
}
