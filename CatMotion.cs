using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DayDayCat
{
    // All frames include the cat, lighting and props. The GIFs use complete
    // transparent canvases, so elapsed time can skip frames without artifacts.
    sealed class CatFilm
    {
        readonly BitmapSource[] frames;
        public int Count { get { return frames.Length; } }
        public int Duration { get { return (int)Math.Round(frames.Length * 1000.0 / 60); } }

        public CatFilm(string name, bool poster = false)
        {
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name + ".gif"))
            {
                var gif = new GifBitmapDecoder(stream, BitmapCreateOptions.PreservePixelFormat,
                    poster ? BitmapCacheOption.OnDemand : BitmapCacheOption.OnLoad);
                frames = new BitmapSource[poster ? 1 : gif.Frames.Count];
                for (int i = 0; i < frames.Length; i++)
                {
                    var frame = gif.Frames[i];
                    frame.Freeze();
                    if (!poster) frames[i] = frame;
                    else
                    {
                        // Don't retain the decoder and every frame for each
                        // settings thumbnail. Keep only the seated view.
                        BitmapSource still = frame;
                        if (frame.PixelWidth > 213)
                            still = new CroppedBitmap(frame, new System.Windows.Int32Rect(
                                (frame.PixelWidth-142)/2,frame.PixelHeight-126,142,126));
                        var copy = new WriteableBitmap(still);
                        copy.Freeze();
                        frames[i] = copy;
                    }
                }
            }
        }

        public BitmapSource At(double milliseconds)
        {
            // Quantize only once. Rounding frame boundaries to whole ms and
            // truncating the clock repeated frame zero and skipped frame one.
            int i = (int)Math.Floor(milliseconds * 60.0 / 1000 + .5);
            return frames[Math.Max(0, Math.Min(i, frames.Length-1))];
        }
    }

    public partial class Widget
    {
        static readonly string[] Breeds = { "Calico", "Ragdoll", "Siamese", "Tabby", "Blue", "Ginger", "Tuxedo", "Black", "Bangs" };
        static readonly string[] BreedNames = { "三花", "灰白布偶", "暹罗", "虎皮", "英短蓝猫", "橘白", "奶牛猫", "黑猫", "八嘎猫" };
        static string BreedName(string id) { return BreedNames[Array.IndexOf(Breeds, id)]; }

        enum Activity { Rest, Blink, Pet, Eat, Wand, Ball, Stretch, Wash, Nap, Knock }
        readonly Dictionary<string, BitmapSource> portraits = new Dictionary<string, BitmapSource>();
        string activeBreed;
        Activity activity, queued;
        CatFilm film;
        string preparedName;
        Task<CatFilm> prepared;
        int loadGeneration;

        BitmapSource Portrait(string breed)
        {
            BitmapSource portrait;
            if (!portraits.TryGetValue(breed, out portrait))
                portraits[breed] = portrait = new CatFilm(breed + ".Blink",true).At(0);
            return portrait;
        }

        // The larger transparent canvas leaves room to jump. Its centre and
        // bottom edge stay fixed relative to the food and toy buttons.
        void Picture(BitmapSource frame)
        {
            if (frame == kitten.Source) return;
            bool expanded = frame.PixelWidth > 213;
            double width = expanded ? frame.PixelWidth : 142;
            double height = expanded ? frame.PixelHeight : 126;
            if (width != kitten.Width || height != kitten.Height)
            {
                kitten.Width = width;
                kitten.Height = height;
            }
            kitten.Source = frame;
        }

        void ShowBreed(string breed)
        {
            if (cat == null) return;
            if (Array.IndexOf(Breeds, breed) < 0) breed = Breeds[0];
            if (breed == activeBreed) return;
            activeBreed = breed;
            cat.Title = "DayDayCat · " + BreedName(breed);
            if (activity == Activity.Rest) Picture(Portrait(breed));
            else LoadClip(resumeAt + elapsed.Elapsed.TotalSeconds);
        }

        void Perform(Activity next)
        {
            if (cat == null || eating || next == Activity.Rest) return;
            if (activity == Activity.Rest) { StartFilm(next); return; }
            // Finish the recovery at its original speed and join at rest.
            queued = next;
            if (cat.IsVisible && prepared == null)
            {
                string name = activeBreed + "." + next;
                preparedName = name;
                prepared = Task.Run(() => new CatFilm(name));
            }
        }

        void StartFilm(Activity next)
        {
            activity = next;
            queued = Activity.Rest;
            LoadClip(0);
        }

        double resumeAt;
        TimeSpan? firstRender;

        async void LoadClip(double start)
        {
            string name = activeBreed + "." + activity;
            int generation = ++loadGeneration;
            CompositionTarget.Rendering -= RenderMotion;
            elapsed.Reset();
            film = null;
            var pending = preparedName == name ? prepared : null;
            prepared = null;
            preparedName = null;
            // A visible widget can keep responding while WIC parses hundreds
            // of GIF frames. The offscreen test renderer samples synchronously.
            CatFilm loaded;
            try
            {
                loaded = cat.IsVisible ? await (pending ?? Task.Run(() => new CatFilm(name))) : new CatFilm(name);
            }
            catch (Exception)
            {
                if (generation == loadGeneration && cat != null)
                {
                    StopMotion();
                    Notify("动画载入失败，请检查程序文件。");
                }
                return;
            }
            if (generation != loadGeneration || cat == null) return;
            film = loaded;
            resumeAt = start;
            Picture(film.At(start * 1000));
            firstRender = null;
            CompositionTarget.Rendering += RenderMotion;
            elapsed.Restart();
        }

        void RenderMotion(object sender, EventArgs args)
        {
            var time = ((RenderingEventArgs)args).RenderingTime;
            if (!firstRender.HasValue) firstRender = time;
            Animate(resumeAt + (time - firstRender.Value).TotalSeconds);
        }

        void Animate(double seconds)
        {
            if (film == null) return;
            if (seconds * 1000 < film.Duration)
            {
                var picture = film.At(seconds * 1000);
                Picture(picture);
            }
            else if (queued != Activity.Rest) StartFilm(queued);
            else StopMotion();
        }

        void StopMotion()
        {
            loadGeneration++;
            resumeAt = 0;
            prepared = null;
            preparedName = null;
            CompositionTarget.Rendering -= RenderMotion;
            elapsed.Reset();
            activity = queued = Activity.Rest;
            film = null;
            Picture(Portrait(activeBreed));
            bowl.IsEnabled = true;
        }
    }
}
