using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DayDayCat
{
    public partial class Widget
    {
        static readonly string[] Breeds = { "Calico", "Ragdoll", "Siamese", "Tabby", "Blue", "Ginger", "Tuxedo", "Black", "Bangs" };
        static readonly string[] BreedNames = { "三花", "灰白布偶", "暹罗", "虎皮", "英短蓝猫", "橘白", "奶牛猫", "黑猫", "八嘎猫" };
        static string BreedName(string id) { return BreedNames[Array.IndexOf(Breeds, id)]; }

        enum Activity { Rest, Blink, Pet, Eat, Wand, Ball, Stretch, Wash, Nap, Knock }
        readonly Dictionary<string, CatFrame> portraits = new Dictionary<string, CatFrame>();
        string activeBreed;
        Activity activity, queued;
        CatFilm film;
        string preparedName;
        Task<CatFilm> prepared;
        int loadGeneration;

        CatFrame Seated(string breed)
        {
            CatFrame portrait;
            if (!portraits.TryGetValue(breed, out portrait))
                portraits[breed] = portrait = CatFilm.Rest(breed);
            return portrait;
        }

        BitmapSource Portrait(string breed) { return Seated(breed).Image; }

        // Keep layout fixed even when a toy enters or leaves the crop.
        // Draw only the current image so empty stage margins stay click-through.
        sealed class CatSprite : FrameworkElement
        {
            public CatFrame Frame { get; private set; }

            public void Show(CatFrame frame)
            {
                if (Frame == frame) return;
                Frame = frame;
                InvalidateVisual();
            }

            protected override void OnRender(DrawingContext drawing)
            {
                var f = Frame;
                if (f != null) drawing.DrawImage(f.Image, new Rect(f.X, f.Y, f.Width, f.Height));
            }
        }

        Task<CatFilm> Prepare(string name)
        {
            var rest = Seated(activeBreed);
            return Task.Run(() => new CatFilm(name, rest, true));
        }

        void ShowBreed(string breed)
        {
            if (cat == null) return;
            if (Array.IndexOf(Breeds, breed) < 0 || !CatPacks.TryLoad(breed)) breed = Breeds[0];
            if (breed == activeBreed) return;
            activeBreed = breed;
            cat.Title = "DayDayCat · " + BreedName(breed);
            if (activity == Activity.Rest) kitten.Show(Seated(breed));
            else LoadClip(playhead);
        }

        void Perform(Activity next)
        {
            if (cat == null || eating || next == Activity.Rest) return;
            if (activity == Activity.Rest) { StartFilm(next); return; }
            // Finish the recovery at its original speed and join at rest.
            queued = next;
            if (cat.IsVisible && preparedName != activeBreed + "." + next)
            {
                string name = activeBreed + "." + next;
                preparedName = name;
                prepared = Prepare(name);
            }
        }

        void StartFilm(Activity next)
        {
            activity = next;
            queued = Activity.Rest;
            LoadClip(0);
        }

        double playhead;
        TimeSpan? previousRender;

        async void LoadClip(double start)
        {
            string name = activeBreed + "." + activity;
            int generation = ++loadGeneration;
            CompositionTarget.Rendering -= RenderMotion;
            elapsed.Reset();
            playhead = start;
            film = null;
            var pending = preparedName == name ? prepared : null;
            prepared = null;
            preparedName = null;
            // Decode a short lead-in off the UI thread. Offscreen tests seek synchronously.
            CatFilm loaded;
            try
            {
                loaded = cat.IsVisible ? await (pending ?? Prepare(name)) : new CatFilm(name, Seated(activeBreed));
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
            kitten.Show(film.At(start * 1000));
            previousRender = null;
            CompositionTarget.Rendering += RenderMotion;
            elapsed.Restart();
        }

        double AdvanceClock(TimeSpan time)
        {
            // A delayed render (e.g. a window move or a machine waking up)
            // must not jump past the paw contact to catch up with wall time.
            if (previousRender.HasValue)
                playhead += Math.Max(0, Math.Min(2.0/60, (time-previousRender.Value).TotalSeconds));
            previousRender = time;
            return playhead;
        }

        void RenderMotion(object sender, EventArgs args)
        {
            var time = ((RenderingEventArgs)args).RenderingTime;
            try { Animate(AdvanceClock(time)); }
            catch (Exception)
            {
                StopMotion();
                Notify("动画帧读取失败，请检查程序文件。");
            }
        }

        void Animate(double seconds)
        {
            if (film == null) return;
            if (seconds * 1000 < film.Duration) kitten.Show(film.At(seconds * 1000));
            else if (queued != Activity.Rest) StartFilm(queued);
            else StopMotion();
        }

        void StopMotion()
        {
            loadGeneration++;
            playhead = 0;
            previousRender = null;
            prepared = null;
            preparedName = null;
            CompositionTarget.Rendering -= RenderMotion;
            elapsed.Reset();
            activity = queued = Activity.Rest;
            film = null;
            kitten.Show(Seated(activeBreed));
            bowl.IsEnabled = true;
        }
    }
}
