using System;
using System.Collections.Generic;
using System.Reflection;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DayDayCat
{
    // All frames include the cat, lighting and props. The GIFs use complete
    // transparent canvases, so elapsed time can skip frames without artifacts.
    sealed class CatFilm
    {
        readonly BitmapSource[] frames;
        readonly int[] ends;
        public int Count { get { return frames.Length; } }
        public int Duration { get { return ends[ends.Length - 1]; } }

        public CatFilm(string name)
        {
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name + ".gif"))
            {
                var gif = new GifBitmapDecoder(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                frames = new BitmapSource[gif.Frames.Count];
                ends = new int[frames.Length];
                int time = 0;
                for (int i = 0; i < frames.Length; i++)
                {
                    var frame = gif.Frames[i];
                    int delay = Convert.ToInt32(((BitmapMetadata)frame.Metadata).GetQuery("/grctlext/Delay"));
                    time += Math.Max(2, delay) * 10;
                    ends[i] = time;
                    frame.Freeze();
                    frames[i] = frame;
                }
            }
        }

        public BitmapSource At(double milliseconds)
        {
            int i = Array.BinarySearch(ends, (int)milliseconds);
            return frames[Math.Min(i < 0 ? ~i : i+1, frames.Length-1)];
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
        double fastForwardAt;

        BitmapSource Portrait(string breed)
        {
            BitmapSource portrait;
            if (!portraits.TryGetValue(breed, out portrait))
                portraits[breed] = portrait = new CatFilm(breed + ".Blink").At(0);
            return portrait;
        }

        void ShowBreed(string breed)
        {
            if (cat == null) return;
            if (Array.IndexOf(Breeds, breed) < 0) breed = Breeds[0];
            if (breed == activeBreed) return;
            activeBreed = breed;
            cat.Title = "DayDayCat · " + BreedName(breed);
            if (activity == Activity.Rest) kitten.Source = Portrait(breed);
            else
            {
                film = new CatFilm(breed + "." + activity);
                Animate(elapsed.Elapsed.TotalSeconds);
            }
        }

        void Perform(Activity next)
        {
            if (cat == null || eating || next == Activity.Rest) return;
            if (activity == Activity.Rest) { StartFilm(next); return; }
            // Finish the current shot at increased speed and join at the
            // common seated frame. Never overlay two cats on a rapid click.
            if (queued == Activity.Rest) fastForwardAt = elapsed.Elapsed.TotalSeconds;
            queued = next;
        }

        void StartFilm(Activity next)
        {
            film = new CatFilm(activeBreed + "." + next);
            activity = next;
            queued = Activity.Rest;
            kitten.Source = film.At(0);
            if (!elapsed.IsRunning) CompositionTarget.Rendering += RenderMotion;
            elapsed.Restart();
        }

        void RenderMotion(object sender, EventArgs args) { Animate(elapsed.Elapsed.TotalSeconds); }

        void Animate(double seconds)
        {
            if (film == null) return;
            if (queued != Activity.Rest) seconds += 1.5 * Math.Max(0, seconds - fastForwardAt);
            if (seconds * 1000 < film.Duration)
            {
                var picture = film.At(seconds * 1000);
                if (kitten.Source != picture) kitten.Source = picture;
            }
            else if (queued != Activity.Rest) StartFilm(queued);
            else StopMotion();
        }

        void StopMotion()
        {
            CompositionTarget.Rendering -= RenderMotion;
            elapsed.Reset();
            activity = queued = Activity.Rest;
            film = null;
            kitten.Source = Portrait(activeBreed);
            bowl.IsEnabled = true;
        }
    }
}
