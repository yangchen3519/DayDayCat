using System;
using System.Windows;
using System.Windows.Media;

namespace DayDayUP
{
    // The cat, floor shadows and toys share one coordinate system and render pass.
    sealed class CatScene : FrameworkElement
    {
        public ImageSource Yarn, Feathers;
        public Action<DrawingContext> PaintScene;
        public const double Swing = 1.2, WandHit = .55;
        public const double FirstHit = 1.15, SecondHit = 2.5, BallEnd = 3.92;
        const double Hold = .105, Radius = 13.5, Floor = 123, CatchX = 21;

        static readonly Brush Coral = ColorBrush("#EF5D50"), Gold = ColorBrush("#FFBA41");
        static readonly Pen Shaft = Stroke(ColorBrush("#794425"), 2.2), Wood = Stroke(ColorBrush("#F2C490"), 1),
            Cord = Stroke(ColorBrush("#AE4D3527"), .95), Grip = Stroke(ColorBrush("#432A1E"), 5.3),
            Leather = Stroke(ColorBrush("#92613F"), 3.7), Brass = Stroke(ColorBrush("#D09A50"), 3.3),
            Shine = Stroke(Brushes.White, 1.3), Spark = Stroke(Gold, 2.7), SleepMark = Stroke(ColorBrush("#305F8A"), 2);
        static readonly Geometry Love = Geometry.Parse("M0 4 C-15 -4 -6 -15 0 -8 C6 -15 15 -4 0 4Z");
        static readonly Geometry Z = Geometry.Parse("M-3 0 H4 L-3 7 H4");
        static readonly Brush Shadow = new RadialGradientBrush(Color.FromArgb(136, 55, 36, 32), Colors.Transparent);
        static readonly Brush Light = new RadialGradientBrush(Color.FromArgb(71, 255, 235, 212), Colors.Transparent)
            { GradientOrigin = new Point(.37, .2), Center = new Point(.37, .2) };

        static SolidColorBrush ColorBrush(string hex)
        {
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            brush.Freeze();
            return brush;
        }

        static Pen Stroke(Brush color, double width)
        {
            var pen = new Pen(color, width) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            pen.Freeze();
            return pen;
        }

        protected override void OnRender(DrawingContext dc) { PaintScene(dc); }

        public void Ground(DrawingContext dc, double x, double lift)
        {
            dc.PushOpacity(.52 - .03 * lift);
            dc.DrawEllipse(Shadow, null, new Point(75 + x, 120), 56 + lift, 5);
            dc.Pop();
        }

        public void Tap(DrawingContext dc, double time)
        {
            dc.PushOpacity(1 - time);
            dc.PushTransform(new TranslateTransform(26 - 6 * time, 105));
            dc.DrawLine(Spark, new Point(-6, -12), new Point(-1, -6));
            dc.DrawLine(Spark, new Point(-11, -1), new Point(-4, 0));
            dc.DrawLine(Spark, new Point(-8, 10), new Point(-2, 6));
            dc.Pop();
            dc.Pop();
        }

        public void Heart(DrawingContext dc, double time) { Mark(dc, time, true); }
        public void Sleep(DrawingContext dc, double time) { Mark(dc, time, false); }

        static void Mark(DrawingContext dc, double time, bool heart)
        {
            dc.PushOpacity(Math.Min(1, Math.Min(time * 8, (1 - time) * 4)));
            dc.PushTransform(new TranslateTransform(108 + time * 9, (heart ? 48 : 58) - time * 31));
            if (heart) dc.DrawGeometry(Coral, Shine, Love);
            else dc.DrawGeometry(null, SleepMark, Z);
            dc.Pop();
            dc.Pop();
        }

        static void Curve(DrawingContext dc, Pen pen, Point a, Point control, Point b)
        {
            var path = new StreamGeometry();
            using (var c = path.Open())
            {
                c.BeginFigure(a, false, false);
                c.QuadraticBezierTo(control, b, true, true);
            }
            path.Freeze();
            dc.DrawGeometry(null, pen, path);
        }

        public void Wand(DrawingContext dc, double t)
        {
            // Alternate low swats and high reaches. The cord trails the moving
            // tip, then the paw sends the feathers swinging away from the cat.
            double angle = (t - WandHit) * Math.PI / Swing;
            double since = t - WandHit;
            double strike = since < 0 ? 0 : since % Swing;
            double kick = Math.Sin(14 * strike) * Math.Exp(-5 * strike);
            double sweep = Math.Cos(2 * angle);
            double high = (1 - Math.Cos(angle)) / 2;
            var handle = new Point(12 + 1.5 * Math.Cos(angle), 124);
            var tip = new Point(24 + 3 * sweep + 5 * high - 3 * kick,
                21 - 15 * high + 4 * Math.Sin(2 * angle) - 4 * kick);
            var curve = new Point(4 + 3 * Math.Sin(2 * angle), (tip.Y + handle.Y) / 2 - 5);
            double swing = .59 - .44 * sweep - .24 * Math.Sin(2 * angle) - .21 * kick;
            var bell = tip + new Vector(19 * Math.Sin(swing), 19 * Math.Cos(swing));
            var end = handle + (curve - handle) * .43;
            var glint = new Vector(-.6, 0);
            dc.PushOpacity(Math.Min(1, Math.Min(t, 4 * Swing - t) / .18));
            Curve(dc, Shaft, end, curve, tip);
            Curve(dc, Wood, end + glint, curve + glint, tip + glint);
            dc.DrawLine(Grip, handle, end);
            dc.DrawLine(Leather, handle + glint, end + glint);
            dc.DrawLine(Wood, handle + 2 * glint, end + 2 * glint);
            dc.DrawLine(Brass, end, end + (curve - handle) * .05);
            Curve(dc, Cord, tip, new Point((tip.X + bell.X) / 2 + 3 * Math.Sin(2 * angle), tip.Y + 11), bell);
            dc.DrawEllipse(Gold, Cord, tip, 1.5, 1.5);
            dc.PushTransform(new TranslateTransform(bell.X, bell.Y));
            dc.PushTransform(new RotateTransform(-30 * swing + 24 * kick + 8 * Math.Sin(2 * angle)));
            dc.DrawImage(Feathers, new Rect(-18, -1, 34, 34));
            dc.Pop();
            dc.Pop();
            dc.Pop();
        }

        public struct YarnState
        {
            public double X, Height, Grip, Opacity;
        }

        public static YarnState YarnAt(double t)
        {
            // Hold the yarn between the paws for a beat before each release.
            // A rolling ball decelerates. Successive bounces lose half their
            // flight time and three quarters of their height.
            bool inbound = t < FirstHit, returning = t >= SecondHit;
            double start = inbound ? 0 : (returning ? SecondHit : FirstHit) + Hold;
            double end = inbound ? FirstHit : returning ? BallEnd - .2 : SecondHit;
            double a = inbound ? 151 : returning ? 142 - CatchX : CatchX;
            double b = inbound ? CatchX : returning ? 68 : 142 - CatchX;
            double elapsed = Math.Max(0, t - start);
            double f = Math.Min(1, elapsed / (end - start));
            double roll = f + (returning ? 1 : .29) * f * (1 - f);
            double flight = inbound ? .33 : returning ? .34 : .47;
            while (flight > .04 && elapsed > flight) { elapsed -= flight; flight *= .5; }
            double touch = Math.Min(Math.Abs(t - FirstHit - Hold / 2), Math.Abs(t - SecondHit - Hold / 2));
            return new YarnState {
                X = a + (b - a) * roll,
                Height = Math.Max(0, 300 * elapsed * (flight - elapsed)),
                Grip = Math.Max(0, Math.Min(1, (Hold / 2 + .095 - touch) / .095)),
                Opacity = Math.Min(1, Math.Max(0, (BallEnd - t) / .24))
            };
        }

        public void Ball(DrawingContext dc, YarnState ball, bool behind)
        {
            if (behind)
            {
                dc.PushOpacity(ball.Opacity * (1 - ball.Height / 25));
                dc.DrawEllipse(Shadow, null, new Point(ball.X, Floor), 18 + ball.Height / 4, 3);
                dc.Pop();
            }
            // Draw once underneath the paws. Only the exposed portion needs
            // to come forward as the ball rolls out from under them.
            if (behind && ball.Grip == 0) return;
            double opacity = behind ? 1 : (1 - ball.Grip) * ball.Opacity;
            if (opacity <= 0) return;
            dc.PushOpacity(opacity);
            dc.PushTransform(new TranslateTransform(ball.X, Floor - Radius - ball.Height + ball.Grip));
            dc.PushTransform(new ScaleTransform(1 + .04 * ball.Grip, 1 - .075 * ball.Grip));
            dc.PushTransform(new RotateTransform((ball.X - CatchX) * 180 / (Math.PI * Radius)));
            dc.DrawImage(Yarn, new Rect(-15.5, -15.5, 31, 31));
            dc.Pop();
            dc.DrawEllipse(Light, null, new Point(), Radius, Radius);
            dc.Pop();
            dc.Pop();
            dc.Pop();
        }
    }
}
